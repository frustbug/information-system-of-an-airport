using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace AirportSystem;

// Main view of the airport information system: menu, flight board of a day, status line.
public class AirportView : UserControl
{
    public const string DefaultFileName = "airport.xml";
    private readonly AirportDataSet data = new();
    private readonly DataGrid flightGrid = ListGrid("FlightGrid");
    private readonly DatePicker boardDate = Date("BoardDate", DateTime.Today);
    private readonly TextBlock status = new() { Name = "AirportStatus", Margin = new Thickness(0, 8, 0, 0) };
    private string fileName = DefaultFileName;
    private DateTime now = DateTime.Now;

    public AirportDataSet Data => data;

    // Current time of the system: the checks and the screenshots set a fixed time.
    public DateTime Now
    {
        get => now;
        set
        {
            now = value;
            boardDate.SelectedDate = new DateTimeOffset(value.Date);
            RefreshFlights();
        }
    }

    public AirportView(string? file = null)
    {
        var menu = new Menu { Margin = new Thickness(-8, 0, 0, 8) };
        var fileMenu = new MenuItem { Header = "File" };
        fileMenu.Items.Add(Item("Save", "SaveMenuItem", Save));
        fileMenu.Items.Add(Item("Reload from file", "ReloadMenuItem", () => LoadFile(fileName)));
        var reference = new MenuItem { Header = "Reference data" };
        reference.Items.Add(Item("Airlines", "AirlineMenuItem", () => ShowTable(data.Airline, "Airlines")));
        reference.Items.Add(Item("Aircraft", "AircraftMenuItem", () => ShowTable(data.Aircraft, "Aircraft",
            new[] { new Lookup("AirlineID", data.Airline, "AirlineName") })));
        reference.Items.Add(Item("Destinations", "DestinationMenuItem", () => ShowTable(data.Destination, "Destinations")));
        reference.Items.Add(Item("Gates", "GateMenuItem", () => ShowTable(data.Gate, "Gates")));
        reference.Items.Add(Item("Passengers", "PassengerMenuItem", () => ShowTable(data.Passenger, "Passengers")));
        var flights = new MenuItem { Header = "Flights" };
        flights.Items.Add(Item("Flight schedule", "ScheduleMenuItem", () => ShowSchedule()));
        flights.Items.Add(Item("Flight card", "FlightCardMenuItem", () => ShowFlightCard()));
        flights.Items.Add(Item("Flight table", "FlightTableMenuItem", () => ShowFlightTable()));
        menu.Items.Add(fileMenu);
        menu.Items.Add(reference);
        menu.Items.Add(flights);
        menu.Items.Add(Item("Ticket sales", "SalesMenuItem", () => ShowSales()));
        menu.Items.Add(Item("Check-in and boarding", "CheckInMenuItem", () => ShowCheckIn()));
        menu.Items.Add(Item("Reports", "ReportsMenuItem", () => ShowReports()));
        menu.Items.Add(Item("About", "AboutMenuItem", () => ShowAbout()));

        flightGrid.LoadingRow += (_, e) => e.Row.Background = RowBrush(e.Row.DataContext as FlightInfo);
        flightGrid.DoubleTapped += (_, _) =>
        {
            if (flightGrid.SelectedItem is FlightInfo f)
                ShowFlightCard(f.FlightID);
        };
        boardDate.SelectedDateChanged += (_, _) => RefreshFlights();

        var header = Row(new TextBlock { Text = "Flight board for", FontSize = 16, FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center }, boardDate,
            Label("yellow – delayed, red – cancelled, grey – departed or arrived; double click opens the flight card"));
        header.Margin = new Thickness(0, 0, 0, 8);
        Content = new DockPanel { Margin = new Thickness(16) };
        var root = (DockPanel)Content;
        DockPanel.SetDock(menu, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(header, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(status, Avalonia.Controls.Dock.Bottom);
        root.Children.Add(menu);
        root.Children.Add(header);
        root.Children.Add(status);
        root.Children.Add(flightGrid);

        LoadFile(file ?? DefaultFileName);
    }

    private Window Owner => TopLevel.GetTopLevel(this) as Window ?? throw new InvalidOperationException("No window.");

    private static IBrush RowBrush(FlightInfo? f) => f?.Status switch
    {
        "Cancelled" => Brushes.MistyRose,
        "Delayed" => Brushes.LightYellow,
        "Departed" or "Arrived" => Brushes.Gainsboro,
        _ => Brushes.Transparent
    };

    // ---------------- main window ----------------
    public void LoadFile(string path)
    {
        fileName = path;
        if (!File.Exists(path))
        {
            AirportDemoData.Fill(data);
            RefreshFlights();
            status.Text += $"   (file {path} not found – example data loaded)";
            return;
        }
        try
        {
            AirportFile.Load(data, path);
            RefreshFlights();
        }
        catch (Exception error) when (AirportFile.IsFileError(error))
        {
            RefreshFlights();
            status.Text = $"Error reading {path}: {error.Message}";
        }
    }

    public void Save()
    {
        try
        {
            AirportFile.Save(data, fileName);
            RefreshFlights();
            status.Text += "   Saved: " + Path.GetFullPath(fileName);
        }
        catch (Exception error) when (AirportFile.IsFileError(error))
        {
            status.Text = $"Error saving {fileName}: {error.Message}";
        }
    }

    public void RefreshFlights()
    {
        DateTime day = boardDate.SelectedDate?.Date ?? Now.Date;
        var list = AirportReports.Flights(data, day);
        ShowList(flightGrid, list);
        status.Text = $"{day:dd.MM.yyyy}: flights {list.Count}   departures {list.Count(f => f.Direction == "Departure")}   "
            + $"arrivals {list.Count(f => f.Direction == "Arrival")}   delayed {list.Count(f => f.Status == "Delayed")}   "
            + $"cancelled {list.Count(f => f.Status == "Cancelled")}   tickets {list.Sum(f => f.Sold)}   "
            + $"checked in {list.Sum(f => f.CheckedIn)}";
    }

    // ---------------- reference data ----------------
    public Window ShowTable(DataTable table, string title, Lookup[]? lookups = null, params string[] readOnly)
    {
        var editor = new DataTableEditor(table, lookups, readOnly)
        {
            Margin = new Thickness(12),
            WhyCannotDelete = AirportService.WhyCannotDelete
        };
        var window = new Window { Title = title, Width = lookups is null ? 900 : 1320, Height = 440, Content = editor };
        window.Closed += (_, _) => RefreshFlights();
        return Show(window);
    }

    // Direct editing of flights; the status and the delay are changed only in the flight schedule.
    public Window ShowFlightTable() => ShowTable(data.Flight, "Flight table", new[]
    {
        new Lookup("AircraftID", data.Aircraft, "RegNumber"), new Lookup("DestinationID", data.Destination, "City"),
        new Lookup("GateID", data.Gate, "GateNumber")
    }, "Status", "DelayMinutes");

    // ---------------- flight schedule ----------------
    public Window ShowSchedule()
    {
        var grid = ListGrid("ScheduleGrid");
        grid.LoadingRow += (_, e) => e.Row.Background = RowBrush(e.Row.DataContext as FlightInfo);
        var day = Date("ScheduleDate", Now.Date);
        var allDays = new CheckBox { Name = "AllDaysCheck", Content = "all days" };
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center };

        var number = new TextBox { Name = "FlightNumberBox", Width = 90, PlaceholderText = "NA 777" };
        var aircraft = Combo("AircraftCombo", data.Aircraft.AsEnumerable().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => new Choice((int)r["AircraftID"], $"{r["RegNumber"]} – {r["Model"]}, "
                + $"{r.GetParentRow("FK_Airline_Aircraft")!["IataCode"]}")), 260);
        var destination = Combo("DestinationCombo", data.Destination.AsEnumerable()
            .Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => new Choice((int)r["DestinationID"], $"{r["City"]} ({r["AirportCode"]})")).OrderBy(c => c.Name), 210);
        var gate = Combo("GateCombo", UiChoices(data.Gate, "GateNumber"), 80);
        var direction = Combo("DirectionCombo", AirportDataSet.Directions.Select((d, i) => new Choice(i, d)), 120);
        var date = Date("FlightDate", Now.Date.AddDays(1));
        var time = new TextBox { Name = "FlightTimeBox", Width = 70, Text = "14:30" };
        var price = Number("BasePrice", 300);
        var delay = Number("DelayMinutes", 30);
        delay.Maximum = 1440;
        var message = Message();
        void Find()
        {
            day.IsEnabled = allDays.IsChecked != true;
            var list = AirportReports.Flights(data, allDays.IsChecked == true ? null : Day(day));
            ShowList(grid, list);
            count.Text = $"Flights: {list.Count}";
        }
        void Change(Action action) => Run(message, () =>
        {
            action();
            Find();
            RefreshFlights();
        });
        DataRow Selected() => grid.SelectedItem is FlightInfo f
            ? data.Flight.Rows.Find(f.FlightID)!
            : throw new ArgumentException("Select a flight in the table.");
        day.SelectedDateChanged += (_, _) => Find();
        allDays.IsCheckedChanged += (_, _) => Find();

        var add = Button("Add flight", "AddFlightButton", () => Change(() =>
        {
            if (!TimeSpan.TryParseExact(time.Text?.Trim(), @"h\:mm", CultureInfo.InvariantCulture, out TimeSpan t)
                || t >= TimeSpan.FromDays(1))
                throw new ArgumentException("Enter the time as HH:mm, for example 14:30.");
            AirportService.AddFlight(data, number.Text ?? "", Id(aircraft), Id(destination), Id(gate),
                (direction.SelectedItem as Choice)!.Name, Day(date).Add(t), price.Value ?? 0);
        }));
        var setDelay = Button("Set delay", "DelayButton",
            () => Change(() => AirportService.DelayFlight(Selected(), (int)(delay.Value ?? 0))));
        var cancel = Button("Cancel flight", "CancelFlightButton", () => Run(message, () =>
        {
            int cancelled = AirportService.CancelFlight(Selected());
            Find();
            RefreshFlights();
            message.Text = $"Flight cancelled, tickets cancelled: {cancelled}.";
        }));
        var depart = Button("Departed", "DepartButton", () => Change(() => AirportService.DepartFlight(Selected())));
        var arrive = Button("Arrived", "ArriveButton", () => Change(() => AirportService.ArriveFlight(Selected())));
        Find();
        var form = new StackPanel { Spacing = 6 };
        form.Children.Add(new TextBlock { Text = "New flight", FontWeight = FontWeight.SemiBold });
        form.Children.Add(Row(Label("Number:"), number, Label("Aircraft:"), aircraft, Label("Destination:"), destination,
            Label("Gate:"), gate, direction));
        form.Children.Add(Row(Label("Date:"), date, Label("Time:"), time, Label("Base price, BYN:"), price, add));
        form.Children.Add(new TextBlock { Text = "Selected flight", FontWeight = FontWeight.SemiBold });
        form.Children.Add(Row(Label("Total delay, min:"), delay, setDelay, cancel, depart, arrive));
        form.Children.Add(message);
        var bar = Row(Label("Day:"), day, allDays, count);
        return Show(new Window { Title = "Flight schedule", Width = 1320, Height = 720, Content = Dock(bar, grid, form) });
    }

    // ---------------- flight card ----------------
    public Window ShowFlightCard(int flightId = 0)
    {
        var tickets = ListGrid("CardTicketsGrid");
        var flight = Combo("CardFlightCombo", FlightChoices(_ => true), 330);
        if (flightId > 0)
            Select(flight, flightId);
        var info = new TextBlock { Name = "FlightCardInfo", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        void Refresh()
        {
            DataRow f = data.Flight.Rows.Find(Id(flight))!;
            DataRow aircraft = f.GetParentRow("FK_Aircraft_Flight")!;
            DataRow destination = f.GetParentRow("FK_Destination_Flight")!;
            ShowList(tickets, AirportReports.Tickets(f));
            int seats = AirportService.Seats(f);
            int holding = f.GetChildRows("FK_Flight_Ticket").Count(AirportService.HoldsSeat);
            decimal fees = AirportService.Sold(f).Sum(AirportService.BaggageFees);
            info.Text = $"{f["FlightNumber"]} {aircraft.GetParentRow("FK_Airline_Aircraft")!["AirlineName"]}, "
                + $"{f["Direction"]} {(AirportService.IsDeparture(f) ? "to" : "from")} {destination["City"]} "
                + $"({destination["AirportCode"]}). Aircraft {aircraft["RegNumber"]} {aircraft["Model"]}, gate "
                + $"{f.GetParentRow("FK_Gate_Flight")!["GateNumber"]}.\n"
                + $"Scheduled {f["ScheduledTime"]:dd.MM.yyyy HH:mm}, expected {AirportService.ExpectedTime(f):HH:mm} "
                + $"(delay {f["DelayMinutes"]} min). Status: {f["Status"]}.";
            if (AirportService.IsDeparture(f))
                info.Text += $"\nSeats {seats}, valid tickets {holding}, free {seats - holding}, on board "
                    + $"{AirportService.Passengers(f)}; load {AirportService.LoadFactor(f):0.#} %. Check-in "
                    + $"{AirportService.CheckInOpens(f):dd.MM HH:mm} – {AirportService.CheckInCloses(f):HH:mm}.\n"
                    + $"Tickets {AirportService.TicketRevenue(f):N2} + baggage fees {fees:N2} = "
                    + $"{AirportService.TicketRevenue(f) + fees:N2} BYN.";
        }
        flight.SelectionChanged += (_, _) => Refresh();
        Refresh();
        return Show(new Window
        {
            Title = "Flight card", Width = 1250, Height = 560,
            Content = Dock(Row(Label("Flight:"), flight), tickets, info)
        });
    }

    // ---------------- ticket sales ----------------
    public Window ShowSales(int flightId = 0)
    {
        var grid = ListGrid("SalesGrid");
        var flight = Combo("SalesFlightCombo",
            FlightChoices(f => AirportService.IsDeparture(f) && AirportService.IsOpen(f) && AirportService.CheckInCloses(f) > Now), 330);
        if (flightId > 0)
            Select(flight, flightId);
        var passenger = Combo("PassengerCombo", data.Passenger.AsEnumerable().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => new Choice((int)r["PassengerID"], $"{r["FullName"]} ({r["PassportNo"]})")).OrderBy(c => c.Name), 300);
        var seat = new TextBox { Name = "SeatBox", Width = 60, PlaceholderText = "12C" };
        var travelClass = Combo("ClassCombo", AirportDataSet.Classes.Select((c, i) => new Choice(i, c)), 120);
        var info = new TextBlock { Name = "SalesInfo", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        var message = Message();
        DataRow? Current() => flight.SelectedItem is Choice { Id: int id } ? data.Flight.Rows.Find(id) : null;
        void Refresh()
        {
            DataRow? f = Current();
            if (f is null)
            {
                grid.ItemsSource = null;
                info.Text = "No open flights for sale.";
                return;
            }
            ShowList(grid, AirportReports.Tickets(f));
            List<string> free = AirportService.FreeSeats(f);
            decimal basePrice = (decimal)f["BasePrice"];
            info.Text = $"Seats {AirportService.Seats(f)}, free {free.Count}: {string.Join(" ", free.Take(24))}"
                + (free.Count > 24 ? " …" : "") + $"\nEconomy {basePrice:N2} BYN, business "
                + $"{AirportService.TicketPrice(basePrice, "Business"):N2} BYN. Sales close at "
                + $"{AirportService.CheckInCloses(f):dd.MM.yyyy HH:mm}.";
        }
        flight.SelectionChanged += (_, _) =>
        {
            message.Text = "";
            Refresh();
        };
        var sell = Button("Sell ticket", "SellButton", () => Run(message, () =>
        {
            DataRow ticket = AirportService.SellTicket(data, Id(flight), Id(passenger), seat.Text ?? "",
                (travelClass.SelectedItem as Choice)!.Name, Now);
            Refresh();
            RefreshFlights();
            message.Text = $"Ticket {ticket["TicketID"]} sold: seat {ticket["SeatNo"]}, {ticket["Price"]:N2} BYN.";
        }));
        var cancel = Button("Cancel selected ticket", "CancelTicketButton", () => Run(message, () =>
        {
            if (grid.SelectedItem is not TicketInfo t)
                throw new ArgumentException("Select a ticket in the table.");
            AirportService.CancelTicket(data.Ticket.Rows.Find(t.TicketID)!);
            Refresh();
            RefreshFlights();
            message.Text = $"Ticket {t.TicketID} cancelled, seat {t.Seat} is free.";
        }));
        Refresh();
        var form = new StackPanel { Spacing = 6 };
        form.Children.Add(info);
        form.Children.Add(Row(Label("Passenger:"), passenger, Label("Seat:"), seat, Label("Class:"), travelClass, sell, cancel));
        form.Children.Add(message);
        return Show(new Window
        {
            Title = "Ticket sales", Width = 1250, Height = 640, Content = Dock(Row(Label("Flight:"), flight), grid, form)
        });
    }

    // ---------------- check-in and boarding ----------------
    public Window ShowCheckIn(int flightId = 0)
    {
        var grid = ListGrid("CheckInGrid");
        grid.LoadingRow += (_, e) => e.Row.Background = (e.Row.DataContext as TicketInfo)?.Status switch
        {
            "Boarded" => Brushes.Honeydew,
            "Checked in" => Brushes.AliceBlue,
            "No-show" or "Cancelled" => Brushes.Gainsboro,
            _ => Brushes.Transparent
        };
        var flight = Combo("CheckInFlightCombo",
            FlightChoices(f => AirportService.IsDeparture(f) && AirportService.IsOpen(f)
                               && AirportService.CheckInOpens(f) <= Now), 330);
        if (flightId > 0)
            Select(flight, flightId);
        var search = new TextBox { Name = "PassengerSearch", Width = 200, PlaceholderText = "name or passport" };
        var bags = new TextBox { Name = "BagWeights", Width = 140, PlaceholderText = "20, 8.5" };
        var info = new TextBlock { Name = "CheckInInfo", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
        var message = Message();
        DataRow? Current() => flight.SelectedItem is Choice { Id: int id } ? data.Flight.Rows.Find(id) : null;
        void Refresh()
        {
            DataRow? f = Current();
            if (f is null)
            {
                grid.ItemsSource = null;
                info.Text = "No flights with open check-in.";
                return;
            }
            ShowList(grid, AirportReports.Tickets(f, search.Text ?? ""));
            DataRow[] all = f.GetChildRows("FK_Flight_Ticket");
            info.Text = $"Check-in {AirportService.CheckInOpens(f):dd.MM HH:mm} – {AirportService.CheckInCloses(f):dd.MM HH:mm}, "
                + $"departure {AirportService.ExpectedTime(f):HH:mm}, gate {f.GetParentRow("FK_Gate_Flight")!["GateNumber"]}.   "
                + $"Booked {all.Count(t => (string)t["Status"] == "Booked")}, checked in "
                + $"{all.Count(t => (string)t["Status"] == "Checked in")}, boarded {all.Count(t => (string)t["Status"] == "Boarded")}.";
        }
        DataRow Selected() => grid.SelectedItem is TicketInfo t
            ? data.Ticket.Rows.Find(t.TicketID)!
            : throw new ArgumentException("Select a passenger in the table.");
        void Change(Func<string> action) => Run(message, () =>
        {
            int index = grid.SelectedIndex;
            string done = action();
            Refresh();
            RefreshFlights();
            grid.SelectedIndex = index;
            message.Text = done;
        });
        flight.SelectionChanged += (_, _) =>
        {
            message.Text = "";
            Refresh();
        };
        search.TextChanged += (_, _) => Refresh();
        var checkIn = Button("Check in", "CheckInButton", () => Change(() =>
        {
            DataRow ticket = Selected();
            decimal fee = AirportService.CheckIn(data, ticket, Now, ParseBags(bags.Text));
            string tags = string.Join(", ", ticket.GetChildRows("FK_Ticket_Baggage").Select(b => b["TagNumber"]));
            return $"Checked in: seat {ticket["SeatNo"]}" + (tags == "" ? ", no baggage" : $", bag tags {tags}")
                + $". Baggage fee {fee:N2} BYN.";
        }));
        var board = Button("Board", "BoardButton", () => Change(() =>
        {
            AirportService.Board(Selected(), Now);
            return "The passenger is on board.";
        }));
        var offload = Button("Offload", "OffloadButton", () => Change(() =>
        {
            AirportService.Offload(Selected());
            return "The passenger and the baggage are removed from the flight.";
        }));
        Refresh();
        var form = new StackPanel { Spacing = 6 };
        form.Children.Add(info);
        form.Children.Add(Row(Label("Bags, kg:"), bags, checkIn, board, offload,
            Label($"Free: Economy 1 bag × 23 kg, Business 2 × 32 kg; extra bag {AirportService.ExtraBagFee:0} BYN, "
                + $"overweight {AirportService.OverweightFeePerKg:0} BYN/kg")));
        form.Children.Add(message);
        return Show(new Window
        {
            Title = "Check-in and boarding (blue – checked in, green – boarded)", Width = 1320, Height = 640,
            Content = Dock(Row(Label("Flight:"), flight, Label("Search:"), search), grid, form)
        });
    }

    // "20, 8.5" or "20; 8,5" -> 20 and 8.5 kg; an empty text means no baggage.
    public static List<decimal> ParseBags(string? text)
    {
        var bags = new List<decimal>();
        string normal = Regex.Replace(text ?? "", @"(\d),(\d)", "$1.$2"); // decimal comma
        foreach (string part in normal.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!decimal.TryParse(part, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal w))
                throw new ArgumentException($"\"{part}\" is not a weight. Enter the weights of bags in kg, for example: 20, 8.5");
            bags.Add(w);
        }
        return bags;
    }

    // ---------------- reports ----------------
    public static readonly string[] ReportNames =
    {
        "Load factor of departures", "Revenue by airline", "Traffic by destination", "Use of gates for a day",
        "On-time performance", "Checked baggage and fees"
    };

    public Window ShowReports(int report = 0)
    {
        var grid = ListGrid("ReportGrid");
        var kind = Combo("ReportCombo", ReportNames.Select((n, i) => new Choice(i, n)), 250);
        var from = Date("ReportFrom", Now.Date.AddDays(-1));
        var to = Date("ReportTo", Now.Date);
        var summary = new TextBlock { Name = "ReportSummary", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        void Build()
        {
            to.IsEnabled = kind.SelectedIndex != 3; // the gates are shown for one day
            DateTime start = Day(from), end = Day(to);
            switch (kind.SelectedIndex)
            {
                case 0:
                    var load = AirportReports.Load(data, start, end);
                    ShowList(grid, load);
                    int seats = load.Sum(l => l.Seats), people = load.Sum(l => l.Passengers);
                    summary.Text = $"Flights: {load.Count}   Seats: {seats}   Passengers: {people}   Average load: "
                        + $"{(seats == 0 ? 0 : 100m * people / seats):0.#} %";
                    break;
                case 1:
                    var revenue = AirportReports.Revenue(data, start, end);
                    ShowList(grid, revenue);
                    summary.Text = $"Tickets: {revenue.Sum(r => r.TicketRevenue):N2}   Baggage fees: "
                        + $"{revenue.Sum(r => r.BaggageFees):N2}   Total: {revenue.Sum(r => r.Total):N2} BYN";
                    break;
                case 2:
                    var traffic = AirportReports.Destinations(data, start, end);
                    ShowList(grid, traffic);
                    summary.Text = $"Departed passengers: {traffic.Sum(t => t.Departed)}   Booked on open flights: "
                        + $"{traffic.Sum(t => t.Booked)}";
                    break;
                case 3:
                    var gates = AirportReports.Gates(data, start);
                    ShowList(grid, gates);
                    summary.Text = $"{start:dd.MM.yyyy}: flights {gates.Sum(g => g.Flights)} at {gates.Count} gates "
                        + "(cancelled flights are not counted)";
                    break;
                case 4:
                    var onTime = AirportReports.OnTime(data, start, end);
                    ShowList(grid, onTime);
                    int done = onTime.Sum(p => p.OnTime + p.Delayed), good = onTime.Sum(p => p.OnTime);
                    summary.Text = $"On time (delay up to {AirportReports.OnTimeMinutes} min): {good} of {done} "
                        + $"({(done == 0 ? 0 : 100m * good / done):0.#} %)   Cancelled: {onTime.Sum(p => p.Cancelled)}";
                    break;
                default:
                    var baggage = AirportReports.Baggage(data, start, end);
                    ShowList(grid, baggage);
                    summary.Text = $"Bags: {baggage.Sum(b => b.Bags)}   Weight: {baggage.Sum(b => b.Weight):N1} kg   "
                        + $"Paid bags: {baggage.Sum(b => b.PaidBags)}   Fees: {baggage.Sum(b => b.Fees):N2} BYN";
                    break;
            }
        }
        kind.SelectedIndex = report;
        kind.SelectionChanged += (_, _) => Build();
        var bar = Row(Label("Report:"), kind, Label("From:"), from, Label("To:"), to, Button("Build", "BuildReportButton", Build));
        Build();
        return Show(new Window { Title = "Reports", Width = 1250, Height = 520, Content = Dock(bar, grid, summary) });
    }

    public Window ShowAbout() => MessageBox(Owner, "About",
        "Airport Information System, version 1.0\n"
        + "Course paper \"Information system of an airport\".\n"
        + "Flight schedule, ticket sales, check-in with baggage, boarding, departures and arrivals, reports.");

    // ---------------- helpers ----------------
    private Window Show(Window window)
    {
        window.Show(Owner);
        return window;
    }

    // Runs an operation of the business layer; a refusal is shown in red instead of a crash, a result – in green.
    private static void Run(TextBlock message, Action action)
    {
        try
        {
            message.Text = "";
            message.Foreground = Brushes.DarkGreen;
            action();
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            message.Foreground = Brushes.Firebrick;
            message.Text = error.Message;
        }
    }

    // Flights for a drop-down list: "NA 101  17.12 07:00 → Moscow" (← for arrivals).
    private IEnumerable<Choice> FlightChoices(Func<DataRow, bool> filter) => data.Flight.AsEnumerable()
        .Where(f => f.RowState != DataRowState.Deleted && filter(f))
        .OrderBy(AirportService.ExpectedTime)
        .Select(f => new Choice((int)f["FlightID"], $"{f["FlightNumber"]}  {AirportService.ExpectedTime(f):dd.MM HH:mm} "
            + $"{(AirportService.IsDeparture(f) ? "→" : "←")} {f.GetParentRow("FK_Destination_Flight")!["City"]}"));

    private static void Select(ComboBox combo, int id) =>
        combo.SelectedItem = combo.Items.OfType<Choice>().FirstOrDefault(c => c.Id == id) ?? combo.SelectedItem;

    private static DatePicker Date(string name, DateTime value) =>
        new() { Name = name, SelectedDate = new DateTimeOffset(value) };

    private static DateTime Day(DatePicker picker) =>
        picker.SelectedDate?.Date ?? throw new ArgumentException("Select a date.");

    private static NumericUpDown Number(string name, decimal value) => new()
    {
        Name = name, Minimum = 0, Maximum = 100000, Value = value, Width = 140, FormatString = "0.##"
    };

    public static Window MessageBox(Window owner, string title, string text)
    {
        var ok = new Button { Content = "OK", Name = "MessageOkButton", HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 80 };
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(ok);
        var window = new Window { Title = title, Width = 520, SizeToContent = SizeToContent.Height, Content = panel, CanResize = false };
        ok.Click += (_, _) => window.Close();
        window.Show(owner);
        return window;
    }

    private static int Id(ComboBox combo) =>
        combo.SelectedItem is Choice { Id: int id } ? id : throw new ArgumentException("Select a value in every list.");

    private static Choice[] UiChoices(DataTable table, string nameColumn)
    {
        string key = table.PrimaryKey[0].ColumnName;
        return table.AsEnumerable().Where(r => r.RowState != DataRowState.Deleted)
            .Select(r => new Choice(r.Field<int>(key), r.Field<string>(nameColumn) ?? "")).OrderBy(c => c.Name).ToArray();
    }

    public static DataGrid ListGrid(string name) => new()
    {
        Name = name, IsReadOnly = true, AutoGenerateColumns = false, CanUserSortColumns = false,
        GridLinesVisibility = DataGridGridLinesVisibility.All, HeadersVisibility = DataGridHeadersVisibility.Column,
        MinHeight = 120
    };

    private static readonly string[] WideColumns = { "Airline", "Passenger", "City", "Destination" };

    // Columns from the properties of the record: money N2, "...Time" with hours, "ScheduledTime" -> "Scheduled time".
    public static void ShowList<T>(DataGrid grid, IList<T> list)
    {
        grid.Columns.Clear();
        foreach (PropertyInfo p in typeof(T).GetProperties())
        {
            string header = Regex.Replace(p.Name, "(?<=[a-z0-9])(?=[A-Z])", " ");
            header = (header[0] + header[1..].ToLower()).Replace(" id", " ID").Replace(" percent", ", %");
            var binding = new Binding(p.Name);
            if (p.PropertyType == typeof(decimal))
                binding.StringFormat = p.Name.Contains("Weight") ? "N1" : "N2";
            else if (p.PropertyType == typeof(DateTime))
                binding.StringFormat = p.Name.EndsWith("Time") ? "dd.MM.yyyy HH:mm" : "dd.MM.yyyy";
            grid.Columns.Add(new DataGridTextColumn
            {
                Header = header, Binding = binding,
                Width = WideColumns.Contains(p.Name) ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto
            });
        }
        grid.ItemsSource = list.ToList();
    }

    private static MenuItem Item(string header, string name, Action action)
    {
        var item = new MenuItem { Header = header, Name = name };
        item.Click += (_, _) => action();
        return item;
    }

    private static Button Button(string text, string name, Action action)
    {
        var button = new Button { Content = text, Name = name };
        button.Click += (_, _) => action();
        return button;
    }

    private static ComboBox Combo(string name, IEnumerable<Choice> items, double width)
    {
        var list = items.ToList();
        return new ComboBox { Name = name, ItemsSource = list, SelectedIndex = list.Count > 0 ? 0 : -1, Width = width };
    }

    private static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static TextBlock Message() => new()
    {
        Name = "ErrorMessage", Foreground = Brushes.Firebrick, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold
    };

    private static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 0, 0, 4) };
        foreach (Control c in controls)
            row.Children.Add(c);
        return row;
    }

    private static DockPanel Dock(Control? top, Control fill, Control? bottom)
    {
        var panel = new DockPanel { Margin = new Thickness(12) };
        if (top is not null)
        {
            top.Margin = new Thickness(0, 0, 0, 8);
            DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
            panel.Children.Add(top);
        }
        if (bottom is not null)
        {
            bottom.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(bottom, Avalonia.Controls.Dock.Bottom);
            panel.Children.Add(bottom);
        }
        panel.Children.Add(fill);
        return panel;
    }
}
