using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace AirportSystem;

public record FlightInfo(int FlightID, string Flight, string Airline, string Direction, string City,
    DateTime ScheduledTime, DateTime ExpectedTime, string Gate, int Seats, int Sold, int CheckedIn, string Status);

public record TicketInfo(int TicketID, string Seat, string Passenger, string Passport, string Class, decimal Price,
    int Bags, decimal BagWeight, decimal BagFees, string Status);

public record LoadInfo(string Flight, DateTime DepartureTime, string Destination, string Aircraft, int Seats,
    int Passengers, decimal LoadPercent, string Status);

public record AirlineRevenue(string Airline, int Flights, int Tickets, decimal TicketRevenue, decimal BaggageFees,
    decimal Total);

public record DestinationTraffic(string City, string Code, int Flights, int Departed, int Booked,
    decimal AverageLoadPercent);

public record GateUse(string Gate, string Terminal, int Flights, int Passengers, DateTime FirstTime, DateTime LastTime);

public record Punctuality(string Airline, int Flights, int OnTime, int Delayed, int Cancelled, decimal AverageDelay,
    decimal OnTimePercent);

public record BaggageInfo(string Flight, DateTime DepartureTime, int Passengers, int Bags, decimal Weight, int PaidBags,
    decimal Fees);

// Element of a drop-down list: Id = null means "all".
public record Choice(int? Id, string Name)
{
    public override string ToString() => Name;
}

// Queries and reports of the information system (Section 3.5), written with LINQ to DataSet.
public static class AirportReports
{
    public const int OnTimeMinutes = 15; // a flight delayed by up to 15 minutes is counted as on time

    private static IEnumerable<DataRow> Rows(DataTable table) =>
        table.AsEnumerable().Where(r => r.RowState != DataRowState.Deleted);

    private static DataRow Aircraft(DataRow flight) => flight.GetParentRow("FK_Aircraft_Flight")!;

    private static DataRow Airline(DataRow flight) => Aircraft(flight).GetParentRow("FK_Airline_Aircraft")!;

    private static DataRow Destination(DataRow flight) => flight.GetParentRow("FK_Destination_Flight")!;

    private static string Gate(DataRow flight) => (string)flight.GetParentRow("FK_Gate_Flight")!["GateNumber"];

    private static DateTime Time(DataRow flight) => flight.Field<DateTime>("ScheduledTime");

    private static bool InPeriod(DataRow flight, DateTime start, DateTime end) =>
        Time(flight) >= start.Date && Time(flight) < end.Date.AddDays(1);

    private static IEnumerable<DataRow> Departures(AirportDataSet data, DateTime start, DateTime end) =>
        Rows(data.Flight).Where(f => AirportService.IsDeparture(f) && InPeriod(f, start, end));

    // Flight by its number and scheduled time (the pair is unique, constraint UQ_Flight_Number_Time).
    public static DataRow FindFlight(AirportDataSet data, string number, DateTime scheduled) =>
        Rows(data.Flight).FirstOrDefault(f => f.Field<string>("FlightNumber") == number && Time(f) == scheduled)
        ?? throw new ArgumentException($"Flight {number} at {scheduled:dd.MM.yyyy HH:mm} does not exist.");

    // Flight board of the main window; a day can be chosen, null – all flights.
    public static List<FlightInfo> Flights(AirportDataSet data, DateTime? day = null) => (
        from f in Rows(data.Flight)
        where day is null || Time(f).Date == day.Value.Date
        let tickets = f.GetChildRows("FK_Flight_Ticket")
        orderby AirportService.ExpectedTime(f), f.Field<int>("FlightID")
        select new FlightInfo(f.Field<int>("FlightID"), f.Field<string>("FlightNumber")!,
            Airline(f).Field<string>("AirlineName")!, f.Field<string>("Direction")!,
            Destination(f).Field<string>("City")!, Time(f), AirportService.ExpectedTime(f), Gate(f),
            AirportService.Seats(f), tickets.Count(AirportService.HoldsSeat),
            tickets.Count(t => t.Field<string>("Status") is "Checked in" or "Boarded"), f.Field<string>("Status")!)).ToList();

    // Passengers of one flight with their bags (passenger list of the flight card, check-in window).
    public static List<TicketInfo> Tickets(DataRow flight, string text = "") => (
        from t in flight.GetChildRows("FK_Flight_Ticket")
        let p = t.GetParentRow("FK_Passenger_Ticket")!
        where p.Field<string>("FullName")!.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
              || p.Field<string>("PassportNo")!.Contains(text.Trim(), StringComparison.OrdinalIgnoreCase)
        orderby SeatRow(t.Field<string>("SeatNo")!), t.Field<string>("SeatNo")
        select new TicketInfo(t.Field<int>("TicketID"), t.Field<string>("SeatNo")!, p.Field<string>("FullName")!,
            p.Field<string>("PassportNo")!, t.Field<string>("TravelClass")!, t.Field<decimal>("Price"),
            t.GetChildRows("FK_Ticket_Baggage").Length, AirportService.BaggageWeight(t), AirportService.BaggageFees(t),
            t.Field<string>("Status")!)).ToList();

    private static int SeatRow(string seat) => int.Parse(seat[..^1]);

    // Report 1: load factor of departure flights for a period.
    public static List<LoadInfo> Load(AirportDataSet data, DateTime start, DateTime end) => (
        from f in Departures(data, start, end)
        where f.Field<string>("Status") != "Cancelled"
        orderby AirportService.ExpectedTime(f)
        select new LoadInfo(f.Field<string>("FlightNumber")!, AirportService.ExpectedTime(f),
            Destination(f).Field<string>("City")!, Aircraft(f).Field<string>("Model")!, AirportService.Seats(f),
            AirportService.IsOpen(f) ? f.GetChildRows("FK_Flight_Ticket").Count(AirportService.HoldsSeat)
                : AirportService.Passengers(f),
            AirportService.LoadFactor(f), f.Field<string>("Status")!)).ToList();

    // Report 2: income from tickets and baggage fees by airline for a period.
    public static List<AirlineRevenue> Revenue(AirportDataSet data, DateTime start, DateTime end) => (
        from f in Departures(data, start, end)
        group f by Airline(f) into g
        let sold = g.SelectMany(AirportService.Sold).ToList()
        let tickets = sold.Sum(t => t.Field<decimal>("Price"))
        let fees = sold.Sum(AirportService.BaggageFees)
        orderby tickets + fees descending
        select new AirlineRevenue(g.Key.Field<string>("AirlineName")!, g.Count(), sold.Count, tickets, fees,
            tickets + fees)).ToList();

    // Report 3: departure flights and passengers by destination for a period.
    public static List<DestinationTraffic> Destinations(AirportDataSet data, DateTime start, DateTime end) => (
        from f in Departures(data, start, end)
        where f.Field<string>("Status") != "Cancelled"
        group f by Destination(f) into g
        let departed = g.Where(f => f.Field<string>("Status") == "Departed").Sum(AirportService.Passengers)
        let booked = g.Where(AirportService.IsOpen)
            .Sum(f => f.GetChildRows("FK_Flight_Ticket").Count(AirportService.HoldsSeat))
        orderby departed + booked descending
        select new DestinationTraffic(g.Key.Field<string>("City")!, g.Key.Field<string>("AirportCode")!, g.Count(),
            departed, booked, Math.Round(g.Average(AirportService.LoadFactor), 1))).ToList();

    // Report 4: use of gates on one day (departures and arrivals).
    public static List<GateUse> Gates(AirportDataSet data, DateTime day) => (
        from f in Rows(data.Flight)
        where Time(f).Date == day.Date && f.Field<string>("Status") != "Cancelled"
        group f by f.GetParentRow("FK_Gate_Flight")! into g
        orderby g.Key.Field<string>("GateNumber")
        select new GateUse(g.Key.Field<string>("GateNumber")!, g.Key.Field<string>("Terminal")!, g.Count(),
            g.Where(AirportService.IsDeparture).Sum(f => f.GetChildRows("FK_Flight_Ticket").Count(AirportService.HoldsSeat)),
            g.Min(AirportService.ExpectedTime), g.Max(AirportService.ExpectedTime))).ToList();

    // Report 5: punctuality of airlines (departures and arrivals) for a period.
    public static List<Punctuality> OnTime(AirportDataSet data, DateTime start, DateTime end) => (
        from f in Rows(data.Flight)
        where InPeriod(f, start, end)
        group f by Airline(f) into g
        let done = g.Where(f => f.Field<string>("Status") != "Cancelled").ToList()
        let onTime = done.Count(f => f.Field<int>("DelayMinutes") <= OnTimeMinutes)
        orderby g.Key.Field<string>("AirlineName")
        select new Punctuality(g.Key.Field<string>("AirlineName")!, g.Count(), onTime, done.Count - onTime,
            g.Count() - done.Count,
            done.Count == 0 ? 0 : Math.Round((decimal)done.Average(f => f.Field<int>("DelayMinutes")), 1),
            done.Count == 0 ? 0 : Math.Round(100m * onTime / done.Count, 1))).ToList();

    // Report 6: checked baggage and fees by departure flight for a period.
    public static List<BaggageInfo> Baggage(AirportDataSet data, DateTime start, DateTime end) => (
        from f in Departures(data, start, end)
        let tickets = f.GetChildRows("FK_Flight_Ticket").Where(t => t.Field<string>("Status") is "Checked in" or "Boarded")
            .ToList()
        let bags = tickets.SelectMany(t => t.GetChildRows("FK_Ticket_Baggage")).ToList()
        where tickets.Count > 0
        orderby AirportService.ExpectedTime(f)
        select new BaggageInfo(f.Field<string>("FlightNumber")!, AirportService.ExpectedTime(f), tickets.Count, bags.Count,
            bags.Sum(b => b.Field<decimal>("Weight")), bags.Count(b => b.Field<decimal>("Fee") > 0),
            bags.Sum(b => b.Field<decimal>("Fee")))).ToList();
}
