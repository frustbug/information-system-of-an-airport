using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace AirportSystem;

// Business rules of the airport (Section 2.7): flight schedule without conflicts of gates and aircraft,
// ticket sales within the capacity of the aircraft, check-in with the baggage allowance, boarding,
// departure with reconciliation of passengers, delays and cancellations.
public static class AirportService
{
    public const int GateIntervalMinutes = 60;      // one gate serves one flight within an hour
    public const int AircraftIntervalMinutes = 120; // the same aircraft needs two hours between flights
    public const int PassengerIntervalHours = 3;    // one passenger cannot be on two flights at the same time
    public const int CheckInOpensHours = 24;
    public const int CheckInClosesMinutes = 40;
    public const decimal MaxBagWeight = 32m;        // heavier bags go as cargo
    public const decimal ExtraBagFee = 60m;         // BYN for each bag above the free number of bags
    public const decimal OverweightFeePerKg = 10m;  // BYN for each kg above the free weight of one bag
    public const decimal BusinessFactor = 2.5m;     // business class price = base price × 2.5

    // Free baggage: number of bags and weight of one bag for each class.
    public static (int Bags, decimal Weight) Allowance(string travelClass) =>
        travelClass == "Business" ? (2, 32m) : (1, 23m);

    public static DateTime ExpectedTime(DataRow flight) =>
        ((DateTime)flight["ScheduledTime"]).AddMinutes((int)flight["DelayMinutes"]);

    public static bool IsDeparture(DataRow flight) => (string)flight["Direction"] == "Departure";

    public static bool IsOpen(DataRow flight) => (string)flight["Status"] is "Scheduled" or "Delayed";

    // A sold ticket that still takes a seat on the aircraft.
    public static bool HoldsSeat(DataRow ticket) => (string)ticket["Status"] is "Booked" or "Checked in" or "Boarded";

    // ---------------- flight schedule ----------------
    public static DataRow AddFlight(AirportDataSet data, string number, int aircraftId, int destinationId, int gateId,
        string direction, DateTime time, decimal basePrice)
    {
        if (string.IsNullOrWhiteSpace(number))
            throw new ArgumentException("Enter the flight number.");
        if (basePrice < 0)
            throw new ArgumentException("Base price cannot be negative.");
        DataRow aircraft = Find(data.Aircraft, aircraftId, "Aircraft");
        Find(data.Destination, destinationId, "Destination");
        DataRow gate = Find(data.Gate, gateId, "Gate");
        CheckGate(gate, time, null);
        CheckAircraft(aircraft, time, null);

        DataRow flight = data.Flight.NewRow();
        flight["FlightNumber"] = number;
        flight["AircraftID"] = aircraftId;
        flight["DestinationID"] = destinationId;
        flight["GateID"] = gateId;
        flight["Direction"] = direction;
        flight["ScheduledTime"] = time;
        flight["BasePrice"] = direction == "Departure" ? basePrice : 0m;
        data.Flight.Rows.Add(flight);
        return flight;
    }

    // Flight that uses the gate less than an hour before or after the time, or null if the gate is free.
    public static DataRow? GateBusyWith(DataRow gate, DateTime time, DataRow? except) =>
        gate.GetChildRows("FK_Gate_Flight")
            .FirstOrDefault(f => f != except && (string)f["Status"] != "Cancelled"
                                 && Math.Abs((ExpectedTime(f) - time).TotalMinutes) < GateIntervalMinutes);

    private static void CheckGate(DataRow gate, DateTime time, DataRow? except)
    {
        DataRow? busy = GateBusyWith(gate, time, except);
        if (busy is not null)
            throw new InvalidOperationException($"Gate {gate["GateNumber"]} is busy: flight {busy["FlightNumber"]} "
                + $"at {ExpectedTime(busy):dd.MM.yyyy HH:mm}. One gate serves one flight within {GateIntervalMinutes} minutes.");
    }

    private static void CheckAircraft(DataRow aircraft, DateTime time, DataRow? except)
    {
        DataRow? busy = aircraft.GetChildRows("FK_Aircraft_Flight")
            .FirstOrDefault(f => f != except && (string)f["Status"] != "Cancelled"
                                 && Math.Abs((ExpectedTime(f) - time).TotalMinutes) < AircraftIntervalMinutes);
        if (busy is not null)
            throw new InvalidOperationException($"Aircraft {aircraft["RegNumber"]} already flies {busy["FlightNumber"]} "
                + $"at {ExpectedTime(busy):dd.MM.yyyy HH:mm}.");
    }

    // Sets the total delay of a flight; the gate must stay free at the new time.
    public static void DelayFlight(DataRow flight, int minutes)
    {
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}: it cannot be delayed.");
        if (minutes <= 0)
            throw new ArgumentException("Delay must be greater than zero.");
        DateTime time = ((DateTime)flight["ScheduledTime"]).AddMinutes(minutes);
        CheckGate(flight.GetParentRow("FK_Gate_Flight")!, time, flight);
        flight["DelayMinutes"] = minutes;
        flight["Status"] = "Delayed";
    }

    // Cancels a flight; all its valid tickets are cancelled (the money is returned to the passengers).
    public static int CancelFlight(DataRow flight)
    {
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}: it cannot be cancelled.");
        int count = 0;
        foreach (DataRow ticket in flight.GetChildRows("FK_Flight_Ticket").Where(HoldsSeat))
        {
            foreach (DataRow bag in ticket.GetChildRows("FK_Ticket_Baggage"))
                bag.Delete();
            ticket["Status"] = "Cancelled";
            count++;
        }
        flight["Status"] = "Cancelled";
        return count;
    }

    // Departure: every checked-in passenger must be on board (a bag never flies without its owner).
    // Passengers who did not come to check-in become No-show.
    public static void DepartFlight(DataRow flight)
    {
        if (!IsDeparture(flight))
            throw new InvalidOperationException("This is an arrival flight: use Arrived.");
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}.");
        int notBoarded = flight.GetChildRows("FK_Flight_Ticket").Count(t => (string)t["Status"] == "Checked in");
        if (notBoarded > 0)
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} cannot depart: {notBoarded} checked-in "
                + "passenger(s) are not on board. Board them or offload them with their baggage.");
        foreach (DataRow ticket in flight.GetChildRows("FK_Flight_Ticket").Where(t => (string)t["Status"] == "Booked"))
            ticket["Status"] = "No-show";
        flight["Status"] = "Departed";
    }

    public static void ArriveFlight(DataRow flight)
    {
        if (IsDeparture(flight))
            throw new InvalidOperationException("This is a departure flight: use Depart.");
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}.");
        flight["Status"] = "Arrived";
    }

    // ---------------- tickets ----------------
    // Sells a ticket. The price is copied from the flight, so a later change of the fare does not change
    // the price of sold tickets.
    public static DataRow SellTicket(AirportDataSet data, int flightId, int passengerId, string seat,
        string travelClass, DateTime now)
    {
        DataRow flight = Find(data.Flight, flightId, "Flight");
        Find(data.Passenger, passengerId, "Passenger");
        if (!IsDeparture(flight) || !IsOpen(flight))
            throw new InvalidOperationException($"Tickets are sold only for open departure flights; flight "
                + $"{flight["FlightNumber"]} is {flight["Status"]}.");
        if (now > CheckInCloses(flight))
            throw new InvalidOperationException($"Sales for flight {flight["FlightNumber"]} closed at "
                + $"{CheckInCloses(flight):dd.MM.yyyy HH:mm} together with check-in.");
        DataRow[] holding = flight.GetChildRows("FK_Flight_Ticket").Where(HoldsSeat).ToArray();
        int seats = Seats(flight);
        if (holding.Length >= seats)
            throw new InvalidOperationException($"No free seats on flight {flight["FlightNumber"]}: all {seats} are sold.");
        seat = (seat ?? "").Trim().ToUpperInvariant();
        if (!SeatNumbers(seats).Contains(seat))
            throw new ArgumentException($"Seat \"{seat}\" does not exist on the aircraft of flight {flight["FlightNumber"]} "
                + $"({seats} seats, {(seats <= 80 ? "A, C, D, F" : "A–F")} in a row).");
        if (holding.Any(t => (string)t["SeatNo"] == seat))
            throw new InvalidOperationException($"Seat {seat} on flight {flight["FlightNumber"]} is already taken.");
        if (holding.Any(t => (int)t["PassengerID"] == passengerId))
            throw new InvalidOperationException("This passenger already has a ticket for the flight.");
        DataRow? other = PassengerBusyWith(data.Passenger.Rows.Find(passengerId)!, flight);
        if (other is not null)
            throw new InvalidOperationException($"The passenger already has a ticket for flight {other["FlightNumber"]} at "
                + $"{ExpectedTime(other):dd.MM.yyyy HH:mm}; two flights of one passenger must be at least "
                + $"{PassengerIntervalHours} hours apart.");

        DataRow ticket = data.Ticket.NewRow();
        ticket["FlightID"] = flightId;
        ticket["PassengerID"] = passengerId;
        ticket["SeatNo"] = seat;
        ticket["TravelClass"] = travelClass;
        ticket["Price"] = TicketPrice((decimal)flight["BasePrice"], travelClass);
        ticket["SaleTime"] = now;
        data.Ticket.Rows.Add(ticket);
        return ticket;
    }

    // Seat numbers row by row: six seats A–F in a row, four seats (A, C, D, F) in small aircraft (up to 80 seats).
    public static IEnumerable<string> SeatNumbers(int seats)
    {
        string letters = seats <= 80 ? "ACDF" : "ABCDEF";
        for (int i = 0; i < seats; i++)
            yield return $"{i / letters.Length + 1}{letters[i % letters.Length]}";
    }

    // Free seats of a flight in the order of the seat map.
    public static List<string> FreeSeats(DataRow flight)
    {
        var taken = flight.GetChildRows("FK_Flight_Ticket").Where(HoldsSeat).Select(t => (string)t["SeatNo"]).ToHashSet();
        return SeatNumbers(Seats(flight)).Where(s => !taken.Contains(s)).ToList();
    }

    // Another flight of the passenger (valid ticket) less than PassengerIntervalHours from this flight, or null.
    public static DataRow? PassengerBusyWith(DataRow passenger, DataRow flight) =>
        passenger.GetChildRows("FK_Passenger_Ticket").Where(HoldsSeat)
            .Select(t => t.GetParentRow("FK_Flight_Ticket")!)
            .FirstOrDefault(f => f != flight
                                 && Math.Abs((ExpectedTime(f) - ExpectedTime(flight)).TotalHours) < PassengerIntervalHours);

    public static decimal TicketPrice(decimal basePrice, string travelClass) =>
        Math.Round(travelClass == "Business" ? basePrice * BusinessFactor : basePrice, 2);

    public static void CancelTicket(DataRow ticket)
    {
        if ((string)ticket["Status"] != "Booked")
            throw new InvalidOperationException($"Only a booked ticket can be cancelled; this one is {ticket["Status"]}.");
        ticket["Status"] = "Cancelled";
    }

    // ---------------- check-in and boarding ----------------
    public static DateTime CheckInOpens(DataRow flight) => ExpectedTime(flight).AddHours(-CheckInOpensHours);

    public static DateTime CheckInCloses(DataRow flight) => ExpectedTime(flight).AddMinutes(-CheckInClosesMinutes);

    // Checks in a passenger with bags; the fee for extra and overweight bags is calculated for each bag.
    public static decimal CheckIn(AirportDataSet data, DataRow ticket, DateTime now, IReadOnlyList<decimal> bags)
    {
        DataRow flight = ticket.GetParentRow("FK_Flight_Ticket")!;
        if ((string)ticket["Status"] != "Booked")
            throw new InvalidOperationException($"Ticket {ticket["TicketID"]} is {ticket["Status"]}: check-in is not possible.");
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}.");
        if (now < CheckInOpens(flight))
            throw new InvalidOperationException($"Check-in for flight {flight["FlightNumber"]} opens at "
                + $"{CheckInOpens(flight):dd.MM.yyyy HH:mm}.");
        if (now > CheckInCloses(flight))
            throw new InvalidOperationException($"Check-in for flight {flight["FlightNumber"]} closed at "
                + $"{CheckInCloses(flight):HH:mm} ({CheckInClosesMinutes} minutes before departure).");
        foreach (decimal weight in bags)
            if (weight <= 0 || weight > MaxBagWeight)
                throw new ArgumentException($"A bag of {weight:0.#} kg is not accepted: one bag must weigh "
                    + $"from 0.1 to {MaxBagWeight:0} kg.");

        var (freeBags, freeWeight) = Allowance((string)ticket["TravelClass"]);
        string code = (string)flight.GetParentRow("FK_Aircraft_Flight")!.GetParentRow("FK_Airline_Aircraft")!["IataCode"];
        decimal total = 0;
        for (int i = 0; i < bags.Count; i++)
        {
            decimal fee = BagFee(i, bags[i], freeBags, freeWeight);
            DataRow bag = data.Baggage.NewRow();
            bag["TicketID"] = ticket["TicketID"];
            bag["TagNumber"] = $"{code}{(int)bag["BaggageID"]:000000}"; // airline code + serial number
            bag["Weight"] = bags[i];
            bag["Fee"] = fee;
            data.Baggage.Rows.Add(bag);
            total += fee;
        }
        ticket["Status"] = "Checked in";
        ticket["CheckInTime"] = now;
        return total;
    }

    // Fee for the bag number index (from 0): an extra bag is paid, and every kg above the free weight is paid.
    public static decimal BagFee(int index, decimal weight, int freeBags, decimal freeWeight) =>
        (index >= freeBags ? ExtraBagFee : 0m) + Math.Ceiling(Math.Max(0m, weight - freeWeight)) * OverweightFeePerKg;

    public static void Board(DataRow ticket, DateTime now)
    {
        DataRow flight = ticket.GetParentRow("FK_Flight_Ticket")!;
        if ((string)ticket["Status"] != "Checked in")
            throw new InvalidOperationException($"Only a checked-in passenger can board; ticket {ticket["TicketID"]} is "
                + $"{ticket["Status"]}.");
        if (!IsOpen(flight))
            throw new InvalidOperationException($"Flight {flight["FlightNumber"]} is {flight["Status"]}.");
        if (now > ExpectedTime(flight))
            throw new InvalidOperationException($"Boarding for flight {flight["FlightNumber"]} is closed.");
        ticket["Status"] = "Boarded";
    }

    // A checked-in passenger who did not come to the gate: the passenger and the bags are removed from the flight.
    public static void Offload(DataRow ticket)
    {
        if ((string)ticket["Status"] is not ("Checked in" or "Boarded"))
            throw new InvalidOperationException($"Ticket {ticket["TicketID"]} is {ticket["Status"]}: nothing to offload.");
        if (!IsOpen(ticket.GetParentRow("FK_Flight_Ticket")!))
            throw new InvalidOperationException("The flight is closed.");
        foreach (DataRow bag in ticket.GetChildRows("FK_Ticket_Baggage"))
            bag.Delete();
        ticket["Status"] = "No-show";
    }

    // ---------------- calculated values ----------------
    public static int Seats(DataRow flight) => (int)flight.GetParentRow("FK_Aircraft_Flight")!["Seats"];

    // Tickets that were paid: everything except cancelled ones (a no-show passenger does not get the money back).
    public static IEnumerable<DataRow> Sold(DataRow flight) =>
        flight.GetChildRows("FK_Flight_Ticket").Where(t => (string)t["Status"] != "Cancelled");

    public static int Passengers(DataRow flight) =>
        flight.GetChildRows("FK_Flight_Ticket").Count(t => (string)t["Status"] == "Boarded");

    // Load factor: passengers on board (for open flights – valid tickets) per seat, %.
    public static decimal LoadFactor(DataRow flight)
    {
        int count = IsOpen(flight) ? flight.GetChildRows("FK_Flight_Ticket").Count(HoldsSeat) : Passengers(flight);
        return Math.Round(100m * count / Seats(flight), 1);
    }

    public static decimal TicketRevenue(DataRow flight) => Sold(flight).Sum(t => (decimal)t["Price"]);

    public static decimal BaggageFees(DataRow ticket) =>
        ticket.GetChildRows("FK_Ticket_Baggage").Sum(b => (decimal)b["Fee"]);

    public static decimal BaggageWeight(DataRow ticket) =>
        ticket.GetChildRows("FK_Ticket_Baggage").Sum(b => (decimal)b["Weight"]);

    // ---------------- helpers ----------------
    // A row used in other tables cannot be deleted (delete rule None).
    public static string? WhyCannotDelete(DataRow row)
    {
        foreach (DataRelation relation in row.Table.ChildRelations)
        {
            if (relation.ChildKeyConstraint?.DeleteRule == Rule.Cascade)
                continue;
            int count = row.GetChildRows(relation).Length;
            if (count > 0)
                return $"it is used in {count} row(s) of the {relation.ChildTable.TableName} table";
        }
        return null;
    }

    public static DataRow Find(DataTable table, int id, string what) =>
        table.Rows.Find(id) ?? throw new ArgumentException($"{what} {id} does not exist.");
}
