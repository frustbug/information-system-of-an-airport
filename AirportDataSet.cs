using System;
using System.Data;
using System.Text.RegularExpressions;

namespace AirportSystem;

// Physical data model of the airport (Chapter 2 of the explanatory note):
// eight tables, seven relations with foreign key constraints, domain checks.
public class AirportDataSet : DataSet
{
    public static readonly string[] Directions = { "Departure", "Arrival" };
    public static readonly string[] FlightStatuses = { "Scheduled", "Delayed", "Departed", "Arrived", "Cancelled" };
    public static readonly string[] TicketStatuses = { "Booked", "Checked in", "Boarded", "No-show", "Cancelled" };
    public static readonly string[] Classes = { "Economy", "Business" };

    public DataTable Airline { get; }
    public DataTable Aircraft { get; }
    public DataTable Destination { get; }
    public DataTable Gate { get; }
    public DataTable Flight { get; }
    public DataTable Passenger { get; }
    public DataTable Ticket { get; }
    public DataTable Baggage { get; }

    public AirportDataSet()
    {
        DataSetName = "AirportDataSet";

        // ----- Reference tables -----
        Airline = new DataTable("Airline");
        DataColumn airlineId = AddKey(Airline, "AirlineID");
        AddText(Airline, "AirlineName", 100, required: true, unique: true);
        AddText(Airline, "IataCode", 2, required: true, unique: true);
        AddText(Airline, "Country", 50);

        Aircraft = new DataTable("Aircraft");
        DataColumn aircraftId = AddKey(Aircraft, "AircraftID");
        DataColumn aircraftAirline = AddInt(Aircraft, "AirlineID");
        AddText(Aircraft, "RegNumber", 10, required: true, unique: true);
        AddText(Aircraft, "Model", 50, required: true);
        AddInt(Aircraft, "Seats").DefaultValue = 1;

        Destination = new DataTable("Destination");
        DataColumn destinationId = AddKey(Destination, "DestinationID");
        AddText(Destination, "City", 50, required: true);
        AddText(Destination, "Country", 50);
        AddText(Destination, "AirportCode", 3, required: true, unique: true);

        Gate = new DataTable("Gate");
        DataColumn gateId = AddKey(Gate, "GateID");
        AddText(Gate, "GateNumber", 5, required: true, unique: true);
        AddText(Gate, "Terminal", 5, required: true).DefaultValue = "1";

        Passenger = new DataTable("Passenger");
        DataColumn passengerId = AddKey(Passenger, "PassengerID");
        AddText(Passenger, "FullName", 100, required: true);
        AddText(Passenger, "PassportNo", 20, required: true, unique: true);
        AddText(Passenger, "Citizenship", 50);
        AddText(Passenger, "Phone", 20);

        // ----- Flight schedule -----
        Flight = new DataTable("Flight");
        DataColumn flightId = AddKey(Flight, "FlightID");
        DataColumn flightNumber = AddText(Flight, "FlightNumber", 8, required: true);
        DataColumn flightAircraft = AddInt(Flight, "AircraftID");
        DataColumn flightDestination = AddInt(Flight, "DestinationID");
        DataColumn flightGate = AddInt(Flight, "GateID");
        AddText(Flight, "Direction", 10, required: true).DefaultValue = "Departure";
        DataColumn flightTime = AddTime(Flight, "ScheduledTime");
        AddInt(Flight, "DelayMinutes").DefaultValue = 0;
        AddText(Flight, "Status", 10, required: true).DefaultValue = "Scheduled";
        AddNumber(Flight, "BasePrice");
        // one flight number cannot be used twice at the same scheduled time
        Flight.Constraints.Add(new UniqueConstraint("UQ_Flight_Number_Time", new[] { flightNumber, flightTime }));

        // ----- Passenger service -----
        Ticket = new DataTable("Ticket");
        DataColumn ticketId = AddKey(Ticket, "TicketID");
        DataColumn ticketFlight = AddInt(Ticket, "FlightID");
        DataColumn ticketPassenger = AddInt(Ticket, "PassengerID");
        AddText(Ticket, "SeatNo", 4, required: true);
        AddText(Ticket, "TravelClass", 10, required: true).DefaultValue = "Economy";
        AddNumber(Ticket, "Price");
        AddTime(Ticket, "SaleTime");
        AddText(Ticket, "Status", 10, required: true).DefaultValue = "Booked";
        AddTime(Ticket, "CheckInTime", required: false); // empty until the passenger is checked in

        Baggage = new DataTable("Baggage");
        AddKey(Baggage, "BaggageID");
        DataColumn baggageTicket = AddInt(Baggage, "TicketID");
        AddText(Baggage, "TagNumber", 12, required: true, unique: true);
        AddNumber(Baggage, "Weight");
        AddNumber(Baggage, "Fee");

        Tables.AddRange(new[] { Airline, Aircraft, Destination, Gate, Passenger, Flight, Ticket, Baggage });

        // ----- Relations (Table 2.3) -----
        AddRelation("FK_Airline_Aircraft", airlineId, aircraftAirline);
        AddRelation("FK_Aircraft_Flight", aircraftId, flightAircraft);
        AddRelation("FK_Destination_Flight", destinationId, flightDestination);
        AddRelation("FK_Gate_Flight", gateId, flightGate);
        AddRelation("FK_Flight_Ticket", flightId, ticketFlight);
        AddRelation("FK_Passenger_Ticket", passengerId, ticketPassenger);
        AddRelation("FK_Ticket_Baggage", ticketId, baggageTicket, cascadeDelete: true);

        // ----- Domain constraints (Section 2.7) -----
        foreach (DataTable table in Tables)
            table.ColumnChanging += CheckValue;
    }

    // After Clear() and ReadXml the AutoIncrement counters keep running, so new keys would have gaps.
    // The counter of every table is set to the largest existing key + 1.
    public void ResetAutoIncrement()
    {
        foreach (DataTable table in Tables)
        {
            DataColumn key = table.PrimaryKey[0];
            int max = 0;
            foreach (DataRow row in table.Rows)
                if (row.RowState != DataRowState.Deleted)
                    max = Math.Max(max, (int)row[key]);
            key.AutoIncrementStep = -1;
            key.AutoIncrementSeed = 0;
            key.AutoIncrementStep = 1;
            key.AutoIncrementSeed = max + 1;
        }
    }

    private static DataColumn AddKey(DataTable table, string name)
    {
        DataColumn column = table.Columns.Add(name, typeof(int));
        column.AutoIncrement = true;
        column.AutoIncrementSeed = 1;
        column.AutoIncrementStep = 1;
        column.AllowDBNull = false;
        column.Unique = true;
        table.PrimaryKey = new[] { column };
        return column;
    }

    private static DataColumn AddText(DataTable table, string name, int maxLength, bool required = false,
        bool unique = false)
    {
        DataColumn column = table.Columns.Add(name, typeof(string));
        column.MaxLength = maxLength;
        column.AllowDBNull = !required;
        column.Unique = unique;
        if (!required)
            column.DefaultValue = "";
        return column;
    }

    private static DataColumn AddInt(DataTable table, string name)
    {
        DataColumn column = table.Columns.Add(name, typeof(int));
        column.AllowDBNull = false;
        return column;
    }

    // Money and weights.
    private static DataColumn AddNumber(DataTable table, string name)
    {
        DataColumn column = table.Columns.Add(name, typeof(decimal));
        column.AllowDBNull = false;
        column.DefaultValue = 0m;
        return column;
    }

    // Date and time (local time of the airport).
    private static DataColumn AddTime(DataTable table, string name, bool required = true)
    {
        DataColumn column = table.Columns.Add(name, typeof(DateTime));
        column.AllowDBNull = !required;
        if (required)
            column.DefaultValue = DateTime.Today;
        column.DateTimeMode = DataSetDateTime.Unspecified;
        return column;
    }

    // Update rule – Cascade; delete rule – None: a row that is used in other tables cannot be deleted.
    // Only the bags of a deleted ticket are deleted together with it.
    private void AddRelation(string name, DataColumn parent, DataColumn child, bool cascadeDelete = false)
    {
        DataRelation relation = Relations.Add(name, parent, child, true);
        ForeignKeyConstraint constraint = relation.ChildKeyConstraint!;
        constraint.UpdateRule = Rule.Cascade;
        constraint.DeleteRule = cascadeDelete ? Rule.Cascade : Rule.None;
        constraint.AcceptRejectRule = AcceptRejectRule.None;
    }

    private static readonly Regex AirlineCode = new("^[A-Z0-9]{2}$");
    private static readonly Regex AirportCodeFormat = new("^[A-Z]{3}$");
    private static readonly Regex SeatFormat = new("^[1-9][0-9]?[A-K]$");

    // Checks every new value before it is written to a row.
    private static void CheckValue(object? sender, DataColumnChangeEventArgs e)
    {
        string table = e.Column!.Table!.TableName;
        string column = e.Column.ColumnName;
        switch (e.ProposedValue)
        {
            case string text:
                text = text.Replace("\r", " ").Replace("\n", " ").Trim();
                if (text.Length == 0 && !e.Column.AllowDBNull)
                    throw new ArgumentException($"{column} must not be empty.");
                if (column is "IataCode" or "AirportCode" or "SeatNo" or "RegNumber" or "FlightNumber")
                    text = text.ToUpperInvariant();
                if (column == "IataCode" && !AirlineCode.IsMatch(text))
                    throw new ArgumentException("IATA airline code must have 2 letters or digits, e.g. B2.");
                if (column == "AirportCode" && !AirportCodeFormat.IsMatch(text))
                    throw new ArgumentException("IATA airport code must have 3 letters, e.g. MSQ.");
                if (column == "SeatNo" && !SeatFormat.IsMatch(text))
                    throw new ArgumentException("Seat must be a row 1–99 and a letter A–K, e.g. 12C.");
                if (column == "Direction" && Array.IndexOf(Directions, text) < 0)
                    throw new ArgumentException("Direction must be Departure or Arrival.");
                if (column == "TravelClass" && Array.IndexOf(Classes, text) < 0)
                    throw new ArgumentException("Class must be Economy or Business.");
                if (column == "Status" && table == "Flight" && Array.IndexOf(FlightStatuses, text) < 0)
                    throw new ArgumentException("Flight status must be " + string.Join(", ", FlightStatuses) + ".");
                if (column == "Status" && table == "Ticket" && Array.IndexOf(TicketStatuses, text) < 0)
                    throw new ArgumentException("Ticket status must be " + string.Join(", ", TicketStatuses) + ".");
                e.ProposedValue = text;
                break;
            case decimal number when number < 0:
                throw new ArgumentException($"{column} cannot be negative.");
            case decimal number when column == "Weight" && (number <= 0 || number > AirportService.MaxBagWeight):
                throw new ArgumentException($"Weight of a bag must be from 0.1 to {AirportService.MaxBagWeight} kg.");
            case int count when column == "Seats" && (count < 1 || count > 600):
                throw new ArgumentException("Seats must be from 1 to 600.");
            case int minutes when column == "DelayMinutes" && (minutes < 0 || minutes > 1440):
                throw new ArgumentException("Delay must be from 0 to 1440 minutes.");
        }
    }
}
