using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace AirportSystem;

// Example data for the first start and for the checks. Airlines, aircraft, passengers and prices are fictional;
// cities and airport codes are real. The data describes 16–18 December 2026 as seen on 17.12.2026 at 10:00.
public static class AirportDemoData
{
    public static readonly DateTime Now = new(2026, 12, 17, 10, 0, 0);

    public static void Fill(AirportDataSet data)
    {
        data.Clear();
        data.ResetAutoIncrement();
        var random = new Random(16);

        data.Airline.Rows.Add(null, "Neman Airways", "NA", "Belarus");
        data.Airline.Rows.Add(null, "Polesie Air", "PL", "Belarus");
        data.Airline.Rows.Add(null, "Silk Road Avia", "SR", "Kazakhstan");
        data.Airline.Rows.Add(null, "Caspian Wings", "CW", "Azerbaijan");
        data.Airline.Rows.Add(null, "Anatolia Jet", "AJ", "Turkey");

        foreach (var (airline, reg, model, seats) in new[]
                 {
                     (1, "EW-501NA", "Boeing 737-800", 186), (1, "EW-502NA", "Embraer 195", 107),
                     (1, "EW-503NA", "Embraer 175", 76), (2, "EW-601PL", "ATR 72-600", 70),
                     (3, "UP-A3201", "Airbus A320", 180), (4, "4K-AZ701", "Airbus A319", 144),
                     (5, "TC-AJA", "Boeing 737-800", 189), (1, "EW-504NA", "Embraer 175", 76),
                     (1, "EW-505NA", "Boeing 737-800", 186)
                 })
            data.Aircraft.Rows.Add(null, airline, reg, model, seats);

        foreach (var (city, country, code) in new[]
                 {
                     ("Moscow", "Russia", "SVO"), ("Saint Petersburg", "Russia", "LED"), ("Istanbul", "Turkey", "IST"),
                     ("Dubai", "UAE", "DXB"), ("Beijing", "China", "PEK"), ("Tbilisi", "Georgia", "TBS"),
                     ("Antalya", "Turkey", "AYT"), ("Batumi", "Georgia", "BUS"), ("Astana", "Kazakhstan", "NQZ"),
                     ("Baku", "Azerbaijan", "GYD"), ("Kaliningrad", "Russia", "KGD")
                 })
            data.Destination.Rows.Add(null, city, country, code);

        foreach (string gate in new[] { "A1", "A2", "A3", "B1", "B2", "B3" })
            data.Gate.Rows.Add(null, gate, gate[0] == 'A' ? "1" : "2");

        AddPassengers(data, random, 1200);

        // Daily timetable: flight number, aircraft, destination, gate (1–3 = A1–A3, 4–6 = B1–B3),
        // departure (true) or arrival, scheduled time, base price of a ticket (BYN).
        (string No, int Ac, int Dest, int Gate, bool Dep, string Time, decimal Price)[] daily =
        {
            ("NA 402", 9, 4, 5, false, "06:10", 0), ("AJ 512", 7, 3, 4, false, "06:30", 0),
            ("NA 101", 1, 1, 1, true, "07:00", 280), ("NA 602", 2, 8, 3, false, "07:20", 0),
            ("PL 21", 4, 11, 6, true, "07:40", 230), ("NA 201", 3, 2, 2, true, "08:00", 260),
            ("AJ 513", 7, 3, 4, true, "08:40", 520), ("SR 841", 5, 9, 5, false, "09:00", 0),
            ("NA 301", 2, 6, 3, true, "09:30", 450), ("NA 501", 8, 7, 6, true, "10:20", 520),
            ("NA 401", 9, 4, 5, true, "11:00", 780), ("SR 842", 5, 9, 4, true, "11:15", 610),
            ("PL 22", 4, 11, 6, false, "12:00", 0), ("NA 102", 1, 1, 1, false, "12:10", 0),
            ("CW 155", 6, 10, 4, false, "13:00", 0), ("NA 202", 3, 2, 2, false, "13:30", 0),
            ("NA 105", 1, 1, 1, true, "15:00", 280), ("CW 156", 6, 10, 4, true, "15:20", 540),
            ("NA 302", 2, 6, 3, false, "16:40", 0), ("NA 203", 3, 2, 2, true, "17:00", 260),
            ("NA 502", 8, 7, 6, false, "17:50", 0), ("AJ 514", 7, 3, 4, false, "18:30", 0),
            ("NA 601", 2, 8, 3, true, "18:45", 470), ("SR 851", 5, 5, 5, true, "19:30", 1150),
            ("NA 106", 1, 1, 1, false, "20:20", 0), ("AJ 515", 7, 3, 4, true, "20:40", 520),
            ("NA 204", 3, 2, 2, false, "21:00", 0),
        };
        var flights = new Dictionary<(int Day, string No), DataRow>();
        for (int day = 16; day <= 18; day++)
            foreach (var f in daily)
            {
                DateTime time = new DateTime(2026, 12, day).Add(TimeSpan.Parse(f.Time));
                flights[(day, f.No)] = AirportService.AddFlight(data, f.No, f.Ac, f.Dest, f.Gate,
                    f.Dep ? "Departure" : "Arrival", time, f.Price);
            }

        foreach (var (day, no, minutes) in new[]
                 {
                     (16, "NA 402", 15), (16, "AJ 513", 70), (16, "SR 841", 25), (16, "NA 401", 35), (16, "NA 105", 10),
                     (17, "AJ 512", 45), (17, "NA 201", 20), (17, "SR 842", 40), (18, "NA 301", 30)
                 })
            AirportService.DelayFlight(flights[(day, no)], minutes);

        int[] passengers = data.Passenger.AsEnumerable().Select(p => (int)p["PassengerID"]).ToArray();
        foreach (DataRow flight in flights.Values.Where(AirportService.IsDeparture))
            SellTickets(data, flight, passengers, random);

        // Some passengers return their tickets before check-in.
        foreach (DataRow ticket in data.Ticket.Rows.Cast<DataRow>().Where(_ => random.NextDouble() < 0.03).ToList())
            AirportService.CancelTicket(ticket);

        // Bad weather in Kaliningrad on 16 December; the Baku aircraft is out of service on 17 December.
        foreach (var key in new[] { (16, "PL 21"), (16, "PL 22"), (17, "CW 156") })
            AirportService.CancelFlight(flights[key]);

        foreach (DataRow flight in flights.Values.Where(AirportService.IsOpen).OrderBy(AirportService.ExpectedTime))
            if (AirportService.IsDeparture(flight))
                Serve(data, flight, random);
            else if (AirportService.ExpectedTime(flight) <= Now)
                AirportService.ArriveFlight(flight);

        data.AcceptChanges();
    }

    private static void SellTickets(AirportDataSet data, DataRow flight, int[] passengers, Random random)
    {
        DateTime expected = AirportService.ExpectedTime(flight);
        int seats = AirportService.Seats(flight);
        double load = 0.55 + random.NextDouble() * 0.4;
        if (expected.Date > Now.Date)
            load *= 0.85; // tickets for tomorrow are still on sale
        int count = (int)(seats * load);
        List<string> seatMap = AirportService.SeatNumbers(seats).OrderBy(_ => random.Next()).Take(count).ToList();
        List<int> people = passengers.OrderBy(_ => random.Next())
            .Where(p => AirportService.PassengerBusyWith(data.Passenger.Rows.Find(p)!, flight) is null).Take(count).ToList();
        for (int i = 0; i < count; i++)
        {
            bool business = seats >= 100 && int.Parse(seatMap[i][..^1]) <= 2; // rows 1–2 of large aircraft
            DateTime sale = expected.AddMinutes(-random.Next(30 * 60, 30 * 24 * 60));
            if (sale > Now)
                sale = Now.AddMinutes(-random.Next(60, 48 * 60));
            AirportService.SellTicket(data, (int)flight["FlightID"], people[i], seatMap[i],
                business ? "Business" : "Economy", sale);
        }
    }

    // Check-in, boarding and departure of a flight according to the time Now.
    private static void Serve(AirportDataSet data, DataRow flight, Random random)
    {
        DateTime expected = AirportService.ExpectedTime(flight);
        DateTime opens = AirportService.CheckInOpens(flight), closes = AirportService.CheckInCloses(flight);
        if (Now < opens)
            return;
        DateTime until = Now < closes ? Now : closes;
        double share = Now < closes ? 0.9 * (Now - opens).TotalMinutes / (closes - opens).TotalMinutes : 0.93;

        List<DataRow> tickets = flight.GetChildRows("FK_Flight_Ticket").Where(t => (string)t["Status"] == "Booked").ToList();
        foreach (DataRow ticket in tickets)
        {
            DateTime from = (DateTime)ticket["SaleTime"] > opens ? (DateTime)ticket["SaleTime"] : opens;
            if (random.NextDouble() >= share || from >= until)
                continue;
            AirportService.CheckIn(data, ticket, Between(random, from, until), Bags(random, (string)ticket["TravelClass"]));
        }
        if (Now < closes)
            return; // check-in is still open

        List<DataRow> checkedIn = flight.GetChildRows("FK_Flight_Ticket")
            .Where(t => (string)t["Status"] == "Checked in").ToList();
        if (expected > Now)
        {
            // Boarding is in progress: part of the passengers are already on board.
            foreach (DataRow ticket in checkedIn.Where(_ => random.NextDouble() < 0.6))
                AirportService.Board(ticket, Now.AddMinutes(-random.Next(1, 15)));
            return;
        }
        if (checkedIn.Count > 0 && random.NextDouble() < 0.3)
        {
            AirportService.Offload(checkedIn[0]); // the passenger did not come to the gate
            checkedIn.RemoveAt(0);
        }
        foreach (DataRow ticket in checkedIn)
            AirportService.Board(ticket, expected.AddMinutes(-random.Next(10, 35)));
        AirportService.DepartFlight(flight);
    }

    private static List<decimal> Bags(Random random, string travelClass)
    {
        var bags = new List<decimal>();
        double r = random.NextDouble();
        int count = travelClass == "Business" ? 1 + random.Next(2) : r < 0.35 ? 0 : r < 0.93 ? 1 : 2;
        for (int i = 0; i < count; i++)
        {
            double weight = travelClass == "Business" ? 10 + random.NextDouble() * 20
                : random.NextDouble() < 0.1 ? 23.1 + random.NextDouble() * 6 : 7 + random.NextDouble() * 16;
            bags.Add(Math.Round((decimal)weight, 1));
        }
        return bags;
    }

    private static DateTime Between(Random random, DateTime from, DateTime to) =>
        from.AddMinutes(random.Next((int)(to - from).TotalMinutes + 1));

    private static void AddPassengers(AirportDataSet data, Random random, int count)
    {
        // citizenship, share, passport prefix, phone code, male names, male surnames, female names, female surnames
        var nations = new (string Country, double Share, string Prefix, string Phone, string[] Mn, string[] Ms,
            string[] Fn, string[] Fs)[]
        {
            ("Belarus", 0.60, "MP", "+375 29",
                new[] { "Aliaksandr", "Dzmitry", "Siarhei", "Andrei", "Pavel", "Ivan", "Maksim", "Artsiom", "Uladzimir", "Mikhail" },
                new[] { "Kavaliou", "Novik", "Hrytsuk", "Shautsou", "Bialou", "Karpovich", "Lukashevich", "Marozau", "Zhuk", "Tsimashenka" },
                new[] { "Hanna", "Volha", "Maryia", "Darya", "Katsiaryna", "Iryna", "Tatsiana", "Alena", "Yuliya", "Natallia" },
                new[] { "Kavaliova", "Novik", "Hrytsuk", "Shautsova", "Bialova", "Karpovich", "Lukashevich", "Marozava", "Zhuk", "Tsimashenka" }),
            ("Russia", 0.15, "75", "+7 916",
                new[] { "Sergei", "Alexei", "Nikolai", "Dmitry", "Igor", "Roman" },
                new[] { "Ivanov", "Smirnov", "Kuznetsov", "Popov", "Sokolov", "Volkov" },
                new[] { "Elena", "Olga", "Svetlana", "Anastasia", "Ksenia", "Polina" },
                new[] { "Ivanova", "Smirnova", "Kuznetsova", "Popova", "Sokolova", "Volkova" }),
            ("Kazakhstan", 0.05, "N", "+7 701",
                new[] { "Arman", "Yerlan", "Nurlan", "Daniyar" }, new[] { "Abenov", "Seitkali", "Zhakupov", "Omarov" },
                new[] { "Aigerim", "Dana", "Madina", "Saule" }, new[] { "Abenova", "Seitkali", "Zhakupova", "Omarova" }),
            ("Turkey", 0.06, "U", "+90 532",
                new[] { "Mehmet", "Emre", "Burak", "Can" }, new[] { "Yilmaz", "Kaya", "Demir", "Sahin" },
                new[] { "Elif", "Zeynep", "Ayse", "Selin" }, new[] { "Yilmaz", "Kaya", "Demir", "Sahin" }),
            ("China", 0.05, "E", "+86 139",
                new[] { "Wei", "Jun", "Hao", "Lei" }, new[] { "Wang", "Li", "Zhang", "Liu" },
                new[] { "Fang", "Mei", "Xiu", "Lin" }, new[] { "Wang", "Li", "Zhang", "Chen" }),
            ("Georgia", 0.04, "16", "+995 599",
                new[] { "Giorgi", "Levan", "Davit", "Irakli" }, new[] { "Beridze", "Kapanadze", "Gelashvili", "Lomidze" },
                new[] { "Nino", "Tamar", "Mariam", "Ana" }, new[] { "Beridze", "Kapanadze", "Gelashvili", "Lomidze" }),
            ("Azerbaijan", 0.05, "C", "+994 50",
                new[] { "Rashad", "Elvin", "Farid", "Orkhan" }, new[] { "Aliyev", "Mammadov", "Huseynov", "Hasanov" },
                new[] { "Leyla", "Aysel", "Gunel", "Nigar" }, new[] { "Aliyeva", "Mammadova", "Huseynova", "Hasanova" }),
        };
        for (int i = 0; i < count; i++)
        {
            double r = random.NextDouble();
            var n = nations[^1];
            foreach (var nation in nations)
            {
                if (r < nation.Share)
                {
                    n = nation;
                    break;
                }
                r -= nation.Share;
            }
            bool female = random.Next(2) == 0;
            string name = female
                ? $"{n.Fs[random.Next(n.Fs.Length)]} {n.Fn[random.Next(n.Fn.Length)]}"
                : $"{n.Ms[random.Next(n.Ms.Length)]} {n.Mn[random.Next(n.Mn.Length)]}";
            string passport = $"{n.Prefix}{1203400 + i * 37:0000000}";
            string phone = $"{n.Phone} {random.Next(100, 999)}-{random.Next(10, 99)}-{random.Next(10, 99)}";
            data.Passenger.Rows.Add(null, name, passport, n.Country, phone);
        }
    }
}
