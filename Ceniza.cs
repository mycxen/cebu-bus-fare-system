using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Spectre.Console;
using Rule = Spectre.Console.Rule;
using Color = Spectre.Console.Color;


//  ROUTES AND STOPS

class Stop
{
    private string name;
    private double kmFromStart;

    public Stop(string name, double kmFromStart)
    {
        this.name = name;
        this.kmFromStart = kmFromStart;
    }

    public string Name { get { return name; } }
    public double KmFromStart { get { return kmFromStart; } }
}

class Route
{
    private string code;
    private string name;
    private string forwardName;   // direction name when going from first stop to last stop
    private string reverseName;   // direction name when going from last stop to first stop
    private List<Stop> stops = new List<Stop>();

    public Route(string code, string name, string forwardName, string reverseName)
    {
        this.code = code;
        this.name = name;
        this.forwardName = forwardName;
        this.reverseName = reverseName;
    }

    public string Code { get { return code; } }
    public string Name { get { return name; } }
    public List<Stop> Stops { get { return stops; } }

    public string ForwardName { get { return forwardName; } }
    public string ReverseName { get { return reverseName; } }

    public void AddStop(string stopName, double kmFromStart)
    {
        stops.Add(new Stop(stopName, kmFromStart));
    }

    // Adds a stop and keeps the stops in order of distance.
    public void InsertStop(string stopName, double kmFromStart)
    {
        stops.Add(new Stop(stopName, kmFromStart));
        stops = stops.OrderBy(s => s.KmFromStart).ToList();
    }

    // Removes a stop. If the first stop is removed, the next stop becomes km 0.
    public void RemoveStopAt(int index)
    {
        stops.RemoveAt(index);
        if (index == 0 && stops.Count > 0)
        {
            double shift = stops[0].KmFromStart;
            List<Stop> moved = new List<Stop>();
            foreach (Stop s in stops)
            {
                moved.Add(new Stop(s.Name, Math.Round(s.KmFromStart - shift, 2)));
            }
            stops = moved;
        }
    }

    public string DirectionName(bool forward)
    {
        if (forward)
        {
            return forwardName;
        }
        return reverseName;
    }

    public string Terminal(bool forward)
    {
        if (stops.Count == 0)
        {
            return "-";
        }
        if (forward)
        {
            return stops[stops.Count - 1].Name;
        }
        return stops[0].Name;
    }

    public double TotalKm
    {
        get
        {
            if (stops.Count == 0)
            {
                return 0;
            }
            return stops[stops.Count - 1].KmFromStart;
        }
    }

    public double GetDistance(Stop fromStop, Stop toStop)
    {
        double km = Math.Abs(toStop.KmFromStart - fromStop.KmFromStart);
        return Math.Round(km, 2);
    }
}


//  CARDS (same design as before)

abstract class Card
{
    private string cardId;
    private string holderName;
    private decimal balance;

    public Card(string cardId, string holderName, decimal startingBalance)
    {
        if (startingBalance < 0)
        {
            throw new ArgumentException("Starting balance cannot be negative.");
        }
        this.cardId = cardId;
        this.holderName = holderName;
        this.balance = startingBalance;
    }

    public string CardId { get { return cardId; } }
    public string HolderName { get { return holderName; } }
    public decimal Balance { get { return balance; } }
    public void LoadBalance(decimal amount)
    {
        if (amount <= 0)
        {
            throw new ArgumentException("Load amount must be more than zero.");
        }
        balance += amount;
    }

    public void Deduct(decimal amount)
    {
        if (amount > balance)
        {
            throw new InvalidOperationException("Insufficient balance.");
        }
        balance -= amount;
    }

    public abstract decimal ComputeFare(decimal baseFare);
    public abstract string TypeName { get; }
}

class RegularCard : Card
{
    public RegularCard(string cardId, string holderName, decimal startingBalance)
        : base(cardId, holderName, startingBalance)
    {
    }

    public override string TypeName { get { return "Regular"; } }

    public override decimal ComputeFare(decimal baseFare)
    {
        return baseFare;
    }
}

// Student, Senior Citizen and PWD cards all get a 20% fare discount
// (RA 11314 for students, RA 9994 for senior citizens, RA 10754 for PWDs).
class DiscountedCard : Card
{
    private string category;   // Student, Senior Citizen or PWD

    public DiscountedCard(string cardId, string holderName, decimal startingBalance, string category)
        : base(cardId, holderName, startingBalance)
    {
        if (category != "Student" && category != "Senior Citizen" && category != "PWD")
        {
            category = "Student";
        }
        this.category = category;
    }

    public override string TypeName { get { return category; } }

    public override decimal ComputeFare(decimal baseFare)
    {
        return Math.Round(baseFare * 0.80m, 2); // 20% discount
    }
}

// The 4 passenger types and how to make a card (or a fare rule) for each one.
static class PassengerTypes
{
    public static readonly string[] Names = { "Regular", "Student", "Senior Citizen", "PWD" };

    public static readonly string[] MenuOptions =
    {
        "Regular",
        "Student (20% off)",
        "Senior Citizen (20% off)",
        "PWD - person with disability (20% off)"
    };

    // type: 1 = Regular, 2 = Student, 3 = Senior Citizen, 4 = PWD
    public static Card Make(int type, string cardId, string holderName, decimal startingBalance)
    {
        if (type <= 1 || type > 4)
        {
            return new RegularCard(cardId, holderName, startingBalance);
        }
        return new DiscountedCard(cardId, holderName, startingBalance, Names[type - 1]);
    }
}


//  USER ACCOUNTS (one class per role)

abstract class User
{
    private string username;
    private string password;   // saved as plain text so the data files stay readable
    private string fullName;
    private string extra; // driver: license no. | commuter: card ID | others: empty

    public User(string username, string password, string fullName, string extra)
    {
        this.username = username;
        this.password = password;
        this.fullName = fullName;
        this.extra = extra;
    }

    public string Username { get { return username; } }
    public string Password { get { return password; } }
    public string FullName { get { return fullName; } }
    public string Extra { get { return extra; } }
    public abstract string Role { get; }
    public bool Active { get; set; } = true;   // a deactivated account cannot log in
    public string SecurityQuestion { get; set; } = "";   // "" = no security question set yet
    public string SecurityAnswer { get; set; } = "";     // saved in lowercase

    // Answers are compared without caring about capital letters or extra spaces.
    public static string CleanAnswer(string answer)
    {
        return answer.Trim().ToLower();
    }

    public bool CheckAnswer(string answer)
    {
        return SecurityAnswer != "" && SecurityAnswer == CleanAnswer(answer);
    }

    // Copies the settings that are not part of User.Create (used when a password changes).
    public void CopySettingsFrom(User other)
    {
        Active = other.Active;
        SecurityQuestion = other.SecurityQuestion;
        SecurityAnswer = other.SecurityAnswer;
    }

    public bool CheckPassword(string typedPassword)
    {
        return password == typedPassword;
    }

    public static User? Create(string role, string username, string password, string fullName, string extra)
    {
        switch (role)
        {
            case "Admin": return new Admin(username, password, fullName, extra);
            case "Driver": return new Driver(username, password, fullName, extra);
            case "Conductor": return new Conductor(username, password, fullName, extra);
            case "Commuter": return new Commuter(username, password, fullName, extra);
            default: return null;
        }
    }
}

class Admin : User
{
    public Admin(string u, string h, string n, string e) : base(u, h, n, e) { }
    public override string Role { get { return "Admin"; } }
}

class Driver : User
{
    public Driver(string u, string h, string n, string e) : base(u, h, n, e) { }
    public override string Role { get { return "Driver"; } }
    public string LicenseNo { get { return Extra; } }
}

class Conductor : User
{
    public Conductor(string u, string h, string n, string e) : base(u, h, n, e) { }
    public override string Role { get { return "Conductor"; } }
}

class Commuter : User
{
    public Commuter(string u, string h, string n, string e) : base(u, h, n, e) { }
    public override string Role { get { return "Commuter"; } }
    public string CardId { get { return Extra; } }
}


//  BUS AND TRIP

class Bus
{
    public string Plate { get; }
    public string Model { get; }
    public int Capacity { get; }
    public string OperatorName { get; set; }   // bus company, e.g. Ceres Liner (Vallacar Transit)
    public string RouteCode { get; set; }
    public string DriverUsername { get; set; }
    public string ConductorUsername { get; set; }
    public bool GoingForward { get; set; }
    public int OnBoard { get; set; }   // passengers on this run; set back to 0 at the end of the trip

    public Bus(string plate, string model, int capacity, string operatorName, string routeCode,
               string driverUsername, string conductorUsername, bool goingForward)
    {
        Plate = plate;
        Model = model;
        Capacity = capacity;
        OperatorName = operatorName;
        RouteCode = routeCode;
        DriverUsername = driverUsername;
        ConductorUsername = conductorUsername;
        GoingForward = goingForward;
    }
}

class Trip
{
    public string CardId { get; }
    public string BusPlate { get; }
    public string RouteCode { get; }
    public string BoardingStop { get; }
    public string DestinationStop { get; }
    public string Direction { get; }
    public double DistanceKm { get; }
    public decimal Fare { get; }
    public string FareType { get; }   // Regular, Student, Senior Citizen or PWD
    public DateTime TripTime { get; }

    public Trip(string cardId, string busPlate, string routeCode, string boardingStop,
                string destinationStop, string direction, double distanceKm, decimal fare, string fareType)
        : this(cardId, busPlate, routeCode, boardingStop, destinationStop, direction,
               distanceKm, fare, fareType, DateTime.Now)
    {
    }

    public Trip(string cardId, string busPlate, string routeCode, string boardingStop,
                string destinationStop, string direction, double distanceKm, decimal fare,
                string fareType, DateTime tripTime)
    {
        CardId = cardId;
        BusPlate = busPlate;
        RouteCode = routeCode;
        BoardingStop = boardingStop;
        DestinationStop = destinationStop;
        Direction = direction;
        DistanceKm = distanceKm;
        Fare = fare;
        FareType = fareType;
        TripTime = tripTime;
    }
}

// One cash-in: money loaded onto a card.
class LoadRecord
{
    public string CardId { get; }
    public decimal Amount { get; }
    public string LoadedBy { get; }   // username of the conductor or commuter who loaded it
    public DateTime LoadTime { get; }
    public string Method { get; }     // Cash (at the conductor), GCash, Maya or Card (online in the app)
    public string Reference { get; }  // reference no. of an online payment, "-" for cash

    public LoadRecord(string cardId, decimal amount, string loadedBy, DateTime loadTime, string method, string reference)
    {
        CardId = cardId;
        Amount = amount;
        LoadedBy = loadedBy;
        LoadTime = loadTime;
        Method = method;
        Reference = reference;
    }
}

// A message from the admin, for example a delay or a cancelled trip.
class Announcement
{
    public int Id { get; }
    public string Audience { get; }   // All, Commuters or Staff
    public string PostedBy { get; }
    public DateTime PostedAt { get; }
    public string Message { get; }

    public Announcement(int id, string audience, string postedBy, DateTime postedAt, string message)
    {
        Id = id;
        Audience = audience;
        PostedBy = postedBy;
        PostedAt = postedAt;
        Message = message;
    }
}

// Feedback or a complaint from a commuter, or an incident / passenger issue from the bus crew.
class FeedbackReport
{
    public int Id { get; }
    public string Type { get; }           // Feedback, Complaint, Incident or Passenger issue
    public string FromUsername { get; }
    public string BusPlate { get; }       // "-" if it is not about a bus
    public DateTime CreatedAt { get; }
    public string Message { get; }
    public string Status { get; set; }    // Open or Resolved
    public string Reply { get; set; }     // the admin's reply ("" if none yet)

    public FeedbackReport(int id, string type, string fromUsername, string busPlate, DateTime createdAt,
                          string message, string status, string reply)
    {
        Id = id;
        Type = type;
        FromUsername = fromUsername;
        BusPlate = busPlate;
        CreatedAt = createdAt;
        Message = message;
        Status = status;
        Reply = reply;
    }
}

class FareCalculator
{
    private decimal baseFare = 18.00m;
    private double baseKm = 5;
    private decimal perExtraKm = 2.97m;

    public decimal BaseFare { get { return baseFare; } }
    public double BaseKm { get { return baseKm; } }
    public decimal PerExtraKm { get { return perExtraKm; } }

    public void SetRates(decimal newBaseFare, double newBaseKm, decimal newPerExtraKm)
    {
        if (newBaseFare <= 0 || newBaseKm <= 0 || newPerExtraKm <= 0)
        {
            throw new ArgumentException("Fare rates must be more than zero.");
        }
        baseFare = newBaseFare;
        baseKm = newBaseKm;
        perExtraKm = newPerExtraKm;
    }

    public decimal ComputeBaseFare(double distanceKm)
    {
        if (distanceKm <= baseKm)
        {
            return baseFare;
        }
        decimal extraKm = (decimal)(distanceKm - baseKm);
        return Math.Round(baseFare + extraKm * perExtraKm, 2);
    }
}


//  TABLE VIEW (Spectre.Console table with a title line above it)

static class TableView
{
    public static void Show(string title, string[] headers, List<string[]> rows)
    {
        AnsiConsole.WriteLine();
        Rule rule = new Rule("[bold yellow]" + Markup.Escape(title) + "[/]");
        rule.Justification = Justify.Left;
        AnsiConsole.Write(rule);

        Table table = new Table();
        table.Border = TableBorder.Rounded;
        table.BorderStyle = new Style(Color.Grey);

        for (int i = 0; i < headers.Length; i++)
        {
            table.AddColumn("[bold]" + Markup.Escape(headers[i]) + "[/]");
        }

        if (rows.Count == 0)
        {
            string[] empty = new string[headers.Length];
            for (int i = 0; i < empty.Length; i++)
            {
                empty[i] = "";
            }
            empty[0] = "[grey]No records[/]";
            table.AddRow(empty);
        }
        else
        {
            foreach (string[] row in rows)
            {
                // A row whose first cell starts with "TOTAL" is shown in bold.
                bool totalRow = row.Length > 0 && row[0].StartsWith("TOTAL", StringComparison.OrdinalIgnoreCase);
                string[] safe = new string[row.Length];
                for (int i = 0; i < row.Length; i++)
                {
                    safe[i] = Colorize(row[i]);
                    if (totalRow)
                    {
                        safe[i] = "[bold]" + safe[i] + "[/]";
                    }
                }
                table.AddRow(safe);
            }
        }

        AnsiConsole.Write(table);
    }

    // Gives some cells a colour so the tables are easier to read:
    // status words (Active, Inactive, Open, Resolved) and peso amounts (P123.45).
    private static string Colorize(string cell)
    {
        string safe = Markup.Escape(cell);
        switch (cell)
        {
            case "Active":
            case "Resolved":
                return "[green]" + safe + "[/]";
            case "Inactive":
                return "[red]" + safe + "[/]";
            case "Open":
                return "[yellow]" + safe + "[/]";
            case "Unassigned":
                return "[grey]" + safe + "[/]";
        }
        if (cell.Length > 1 && cell[0] == 'P' &&
            decimal.TryParse(cell.Substring(1), NumberStyles.Number, CultureInfo.InvariantCulture, out decimal _))
        {
            return "[green]" + safe + "[/]";
        }
        if (cell.StartsWith("-P"))
        {
            return "[yellow]" + safe + "[/]";
        }
        return safe;
    }
}


//  CHART VIEW (bar chart and frequency polygon)

static class ChartView
{
    private static void ShowTitle(string title)
    {
        AnsiConsole.WriteLine();
        Rule rule = new Rule("[bold yellow]" + Markup.Escape(title) + "[/]");
        rule.Justification = Justify.Left;
        AnsiConsole.Write(rule);
    }

    // BAR CHART: one bar for each label.
    public static void ShowBars(string title, List<string> labels, List<double> values)
    {
        ShowTitle(title);

        double largest = 0;
        foreach (double v in values)
        {
            if (v > largest)
            {
                largest = v;
            }
        }
        if (largest <= 0)
        {
            AnsiConsole.MarkupLine("[grey]No sales to chart.[/]");
            return;
        }

        // Colours: the highest bar is yellow, the lowest (non-zero) bar is red, the rest are green.
        int highIndex = 0;
        int lowIndex = -1;
        double total = 0;
        for (int i = 0; i < values.Count; i++)
        {
            total += values[i];
            if (values[i] > values[highIndex])
            {
                highIndex = i;
            }
            if (values[i] > 0 && (lowIndex < 0 || values[i] < values[lowIndex]))
            {
                lowIndex = i;
            }
        }

        BarChart chart = new BarChart();
        chart.Width = 70;
        for (int i = 0; i < labels.Count; i++)
        {
            Color barColor = Color.Green;
            if (values[i] <= 0)
            {
                barColor = Color.Grey;
            }
            else if (i == highIndex)
            {
                barColor = Color.Yellow;
            }
            else if (i == lowIndex && labels.Count > 2)
            {
                barColor = Color.Red;
            }
            chart.AddItem(labels[i], Math.Round(values[i], 2), barColor);
        }
        AnsiConsole.Write(chart);

        // One line under the chart: highest, lowest and total.
        string line = "[yellow]■[/] [grey]Highest:[/] " + Markup.Escape(labels[highIndex]) + " (" + Amount(values[highIndex]) + ")";
        if (lowIndex >= 0 && lowIndex != highIndex && labels.Count > 2)
        {
            line += "    [red]■[/] [grey]Lowest:[/] " + Markup.Escape(labels[lowIndex]) + " (" + Amount(values[lowIndex]) + ")";
        }
        line += "    [grey]Total:[/] [bold]" + Amount(total) + "[/]";
        AnsiConsole.MarkupLine(line);
    }

    // 1234.5 -> "1,234.50"; 12 -> "12" (counts of trips have no decimals)
    private static string Amount(double value)
    {
        if (value == Math.Floor(value))
        {
            return value.ToString("#,0", CultureInfo.InvariantCulture);
        }
        return value.ToString("#,0.00", CultureInfo.InvariantCulture);
    }

    // FREQUENCY POLYGON: frequency (y) plotted against the class midpoint (x).
    // One empty class is added before the first class and after the last class
    // so the polygon starts and ends on the x-axis.
    // The line is drawn with braille characters: each text cell holds 2 x 4 small dots,
    // so the lines look smooth instead of blocky.
    public static void ShowPolygon(string title, double[] midpoints, int[] frequencies,
                                   double classWidth, string yTitle, string xTitle)
    {
        ShowTitle(title);

        if (midpoints.Length == 0)
        {
            AnsiConsole.MarkupLine("[grey]No records to chart.[/]");
            return;
        }

        // The points of the polygon (the two end points have a frequency of 0).
        int points = midpoints.Length + 2;
        double[] xs = new double[points];
        int[] fs = new int[points];
        xs[0] = midpoints[0] - classWidth;
        fs[0] = 0;
        for (int i = 0; i < midpoints.Length; i++)
        {
            xs[i + 1] = midpoints[i];
            fs[i + 1] = frequencies[i];
        }
        xs[points - 1] = midpoints[midpoints.Length - 1] + classWidth;
        fs[points - 1] = 0;

        int maxFreq = 1;
        for (int i = 0; i < points; i++)
        {
            if (fs[i] > maxFreq)
            {
                maxFreq = fs[i];
            }
        }

        // y-axis scale: a round step (1, 2, 5, 10, 20, ...) so there are at most 5 labels.
        int[] niceSteps = { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500, 1000, 2000, 5000 };
        int step = niceSteps[niceSteps.Length - 1];
        foreach (int s in niceSteps)
        {
            if ((maxFreq + s - 1) / s <= 5)
            {
                step = s;
                break;
            }
        }
        int ticks = (maxFreq + step - 1) / step;
        int yMax = ticks * step;

        int rowsPerTick = 3;                       // text rows between two y-axis labels
        int colWidth = 10;                         // text columns between two points
        int height = ticks * rowsPerTick + 1;      // text rows of the drawing
        int width = (points - 1) * colWidth + 1;   // text columns of the drawing

        // Position of each point in dots (2 dots per column, 4 dots per row; y = 0 is the x-axis).
        int[] px = new int[points];
        int[] py = new int[points];
        for (int i = 0; i < points; i++)
        {
            px[i] = i * colWidth * 2;
            py[i] = (int)Math.Round((double)fs[i] * ticks * rowsPerTick * 4 / yMax);
        }

        // Draw a straight line of dots from each point to the next one.
        int[,] dots = new int[height, width];
        for (int i = 0; i < points - 1; i++)
        {
            int dx = px[i + 1] - px[i];
            int dy = py[i + 1] - py[i];
            int n = Math.Max(Math.Abs(dx), Math.Abs(dy));
            for (int k = 0; k <= n; k++)
            {
                int x = (int)Math.Round(px[i] + (double)dx * k / n);
                int y = (int)Math.Round(py[i] + (double)dy * k / n);
                SetDot(dots, x, y);
            }
        }

        // Text of the drawing. kind: 0 = empty, 1 = line, 2 = point, 3 = frequency label
        char[,] text = new char[height + 1, width];
        int[,] kind = new int[height + 1, width];
        for (int row = 0; row <= height; row++)
        {
            for (int col = 0; col < width; col++)
            {
                text[row, col] = ' ';
                if (row < height && dots[row, col] != 0)
                {
                    text[row, col] = (char)(0x2800 + dots[row, col]);
                    kind[row, col] = 1;
                }
            }
        }

        // Mark each point with a dot and write its frequency just above it.
        for (int i = 0; i < points; i++)
        {
            int row = py[i] / 4;
            int col = px[i] / 2;
            text[row, col] = '●';
            kind[row, col] = 2;

            string label = fs[i].ToString();
            int start = col - label.Length / 2;
            for (int k = 0; k < label.Length; k++)
            {
                if (start + k >= 0 && start + k < width)
                {
                    text[row + 1, start + k] = label[k];
                    kind[row + 1, start + k] = 3;
                }
            }
        }

        AnsiConsole.MarkupLine("[grey]" + Markup.Escape(yTitle) + "[/]");

        int labelWidth = yMax.ToString().Length;
        for (int row = height; row >= 0; row--)
        {
            bool tickRow = row % rowsPerTick == 0 && row < height;
            string yLabel = "";
            string axisChar = " │";
            if (tickRow)
            {
                yLabel = (row / rowsPerTick * step).ToString();
                axisChar = " ┤";
            }

            StringBuilder line = new StringBuilder();
            line.Append("[grey]" + yLabel.PadLeft(labelWidth) + axisChar + "[/]");

            // Write the row in pieces, one colour per kind of character.
            int c = 0;
            while (c < width)
            {
                int k = kind[row, c];
                StringBuilder piece = new StringBuilder();
                while (c < width && kind[row, c] == k)
                {
                    piece.Append(text[row, c]);
                    c++;
                }
                string pieceText = Markup.Escape(piece.ToString());
                if (k == 1)
                {
                    line.Append("[cyan]" + pieceText + "[/]");
                }
                else if (k == 2)
                {
                    line.Append("[bold yellow]" + pieceText + "[/]");
                }
                else if (k == 3)
                {
                    line.Append("[bold]" + pieceText + "[/]");
                }
                else
                {
                    line.Append(pieceText);
                }
            }
            AnsiConsole.MarkupLine(line.ToString());
        }

        // x-axis line with a tick under every point.
        StringBuilder axis = new StringBuilder();
        for (int col = 0; col < width; col++)
        {
            if (col % colWidth == 0)
            {
                axis.Append('┬');
            }
            else
            {
                axis.Append('─');
            }
        }
        AnsiConsole.MarkupLine("[grey]" + new string(' ', labelWidth) + " └" + axis + "[/]");

        // The fare range of each point written under it, for example "14-35".
        // The first and last points are only there so the line starts and ends at 0, so they get no label.
        char[] labelChars = new char[width + 10];
        for (int i = 0; i < labelChars.Length; i++)
        {
            labelChars[i] = ' ';
        }
        for (int i = 1; i < points - 1; i++)
        {
            double rangeStart = xs[i] - classWidth / 2;
            double rangeEnd = xs[i] + classWidth / 2;
            string label = rangeStart.ToString("0", CultureInfo.InvariantCulture) + "-" +
                           rangeEnd.ToString("0", CultureInfo.InvariantCulture);
            int start = i * colWidth - label.Length / 2;
            if (start < 0)
            {
                start = 0;
            }
            for (int k = 0; k < label.Length && start + k < labelChars.Length; k++)
            {
                labelChars[start + k] = label[k];
            }
        }
        AnsiConsole.MarkupLine("[grey]" + new string(' ', labelWidth + 2) + new string(labelChars).TrimEnd() + "[/]");
        AnsiConsole.MarkupLine("[grey]" + Markup.Escape(xTitle) + "      [/][bold yellow]●[/][grey] = number of trips in that fare range[/]");
        AnsiConsole.MarkupLine("[grey]The line starts and ends at 0 so the shape is closed.[/]");

        // The highest point = the fare range with the most trips.
        int top = 1;
        for (int i = 1; i < points - 1; i++)
        {
            if (fs[i] > fs[top])
            {
                top = i;
            }
        }
        string topRange = (xs[top] - classWidth / 2).ToString("0", CultureInfo.InvariantCulture) + "-" +
                          (xs[top] + classWidth / 2).ToString("0", CultureInfo.InvariantCulture);
        AnsiConsole.MarkupLine("[bold yellow]●[/] Most trips paid [bold]P" + topRange + "[/] (" + fs[top] + " trips).");
    }

    // Braille dot bits: [dot row from the top (0-3), dot column (0-1)]
    private static readonly int[,] BrailleBits =
    {
        { 0x01, 0x08 },
        { 0x02, 0x10 },
        { 0x04, 0x20 },
        { 0x40, 0x80 }
    };

    // Turns on one small dot. x, y are in dots; y = 0 is the bottom.
    private static void SetDot(int[,] dots, int x, int y)
    {
        int col = x / 2;
        int row = y / 4;
        if (row < 0 || row >= dots.GetLength(0) || col < 0 || col >= dots.GetLength(1))
        {
            return;
        }
        int dotColumn = x % 2;
        int dotRowFromTop = 3 - (y % 4);
        dots[row, col] |= BrailleBits[dotRowFromTop, dotColumn];
    }
}



//  FILE STORAGE

class DataStore
{
    private string routesFile = Path.Combine(AppContext.BaseDirectory, "routes.csv");
    private string cardsFile = Path.Combine(AppContext.BaseDirectory, "cards.csv");
    private string tripsFile = Path.Combine(AppContext.BaseDirectory, "trips.csv");
    private string usersFile = Path.Combine(AppContext.BaseDirectory, "users.csv");
    private string busesFile = Path.Combine(AppContext.BaseDirectory, "buses.csv");
    private string loadsFile = Path.Combine(AppContext.BaseDirectory, "loads.csv");
    private string fareFile = Path.Combine(AppContext.BaseDirectory, "fare.csv");
    private string announcementsFile = Path.Combine(AppContext.BaseDirectory, "announcements.csv");
    private string reportsFile = Path.Combine(AppContext.BaseDirectory, "reports.csv");
    private string activityFile = Path.Combine(AppContext.BaseDirectory, "activity.csv");

    // Used only the first time, when the files do not exist yet.
    private string[] defaultRoutes =
    {
        "BRT,Cebu BRT (Il Corso to IT Park),Northbound,Southbound",
        "SOUTH,South Route (CSBT to Carcar),Southbound,Northbound",
        "SOUTHWEST,Southwest Route (CSBT to Bato Port via Moalboal),Southbound,Northbound",
        "SOUTHEAST,Southeast Route (CSBT to Bato Port via Oslob),Southbound,Northbound"
    };

    // Format: routeCode,stopName,kmFromFirstStop  (km is a running total, first stop = 0)
    private string[] defaultStops =
    {
        "BRT,Il Corso,0",
        "BRT,Nustar,1.1",
        "BRT,SM Seaside,2.9",
        "BRT,SM Arena,4.1",
        "BRT,Mambaling,4.8",
        "BRT,CIT,5.8",
        "BRT,V. Rama,6.6",
        "BRT,CSBT,7.4",
        "BRT,CNU,8.05",
        "BRT,Fuente,9.25",
        "BRT,Capitol,9.9",
        "BRT,Sacred Heart,11.4",
        "BRT,Ayala South,12.6",
        "BRT,Pag-IBIG (Ayala),12.9",
        "BRT,Samar Loop,13.85",
        "BRT,Negros Road,14.35",
        "BRT,Luz,15.55",
        "BRT,IT Park,17.05",
        "SOUTH,CSBT,0",
        "SOUTH,CIT-U,1.6",
        "SOUTH,Mambaling,2.6",
        "SOUTH,Pardo,5",
        "SOUTH,Bulacao,6.2",
        "SOUTH,Talisay,10.3",
        "SOUTH,Minglanilla,13.8",
        "SOUTH,Naga,20.1",
        "SOUTH,San Fernando,27.6",
        "SOUTH,Carcar,38.6",
        "SOUTHWEST,CSBT,0",
        "SOUTHWEST,CIT-U,1.6",
        "SOUTHWEST,Mambaling,2.6",
        "SOUTHWEST,Pardo,5",
        "SOUTHWEST,Bulacao,6.2",
        "SOUTHWEST,Talisay,10.3",
        "SOUTHWEST,Minglanilla,13.8",
        "SOUTHWEST,Naga,20.1",
        "SOUTHWEST,San Fernando,27.6",
        "SOUTHWEST,Carcar,38.6",
        "SOUTHWEST,Barili,59.6",
        "SOUTHWEST,Dumanjug,72.6",
        "SOUTHWEST,Ronda,80",
        "SOUTHWEST,Alcantara,83.9",
        "SOUTHWEST,Moalboal,87.8",
        "SOUTHWEST,Badian,96.5",
        "SOUTHWEST,Alegria,112.5",
        "SOUTHWEST,Malabuyoc,128.5",
        "SOUTHWEST,Ginatilan,138.5",
        "SOUTHWEST,Samboan,150.5",
        "SOUTHWEST,Santander,169.5",
        "SOUTHWEST,Bato Port,177.6",
        "SOUTHEAST,CSBT,0",
        "SOUTHEAST,CIT-U,1.6",
        "SOUTHEAST,Mambaling,2.6",
        "SOUTHEAST,Pardo,5",
        "SOUTHEAST,Bulacao,6.2",
        "SOUTHEAST,Talisay,10.3",
        "SOUTHEAST,Minglanilla,13.8",
        "SOUTHEAST,Naga,20.1",
        "SOUTHEAST,San Fernando,27.6",
        "SOUTHEAST,Carcar,38.6",
        "SOUTHEAST,Sibonga,49.6",
        "SOUTHEAST,Argao,65.6",
        "SOUTHEAST,Dalaguete,83.6",
        "SOUTHEAST,Alcoy,91.3",
        "SOUTHEAST,Boljoon,103.3",
        "SOUTHEAST,Oslob,125.3",
        "SOUTHEAST,Santander,142.3",
        "SOUTHEAST,Bato Port,150.4"
    };

    private string[] ReadLines(string file)
    {
        try
        {
            if (!File.Exists(file))
            {
                return new string[0];
            }
            return File.ReadAllLines(file);
        }
        catch (IOException ex)
        {
            AnsiConsole.MarkupLine("[red]Could not read " + Markup.Escape(Path.GetFileName(file)) + ": " + Markup.Escape(ex.Message) + "[/]");
            return new string[0];
        }
    }

    private void WriteLines(string file, List<string> lines)
    {
        try
        {
            File.WriteAllLines(file, lines);
        }
        catch (IOException ex)
        {
            AnsiConsole.MarkupLine("[red]Could not save " + Markup.Escape(Path.GetFileName(file)) + ": " + Markup.Escape(ex.Message) + "[/]");
        }
        catch (UnauthorizedAccessException ex)
        {
            AnsiConsole.MarkupLine("[red]No permission to save " + Markup.Escape(Path.GetFileName(file)) + ": " + Markup.Escape(ex.Message) + "[/]");
        }
    }

    public List<Route> LoadRoutes()
    {
        if (!File.Exists(routesFile))
        {
            WriteLines(routesFile, new List<string>(defaultRoutes));
        }

        List<Route> routes = new List<Route>();
        foreach (string line in ReadLines(routesFile))
        {
            string[] p = line.Split(',');
            if (p.Length != 4)
            {
                continue;
            }
            routes.Add(new Route(p[0].Trim(), p[1].Trim(), p[2].Trim(), p[3].Trim()));
        }

        // Each route has its own stops file: stops_<ROUTECODE>.csv (lines: stopName,km)
        foreach (Route route in routes)
        {
            string file = StopsFileFor(route.Code);
            if (!File.Exists(file))
            {
                List<string> defaults = new List<string>();
                foreach (string line in defaultStops)
                {
                    string[] d = line.Split(',');
                    if (d.Length == 3 && d[0] == route.Code)
                    {
                        defaults.Add(d[1] + "," + d[2]);
                    }
                }
                if (defaults.Count > 0)
                {
                    WriteLines(file, defaults);
                }
            }

            foreach (string line in ReadLines(file))
            {
                string[] p = line.Split(',');
                if (p.Length != 2)
                {
                    continue;
                }
                if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double km))
                {
                    continue;
                }
                route.AddStop(p[0].Trim(), km);
            }
        }
        return routes;
    }

    private string StopsFileFor(string routeCode)
    {
        return Path.Combine(AppContext.BaseDirectory, "stops_" + routeCode + ".csv");
    }

    // Saves routes.csv and the stops file of every route.
    public void SaveRoutes(List<Route> routes)
    {
        List<string> lines = new List<string>();
        foreach (Route r in routes)
        {
            lines.Add(r.Code + "," + r.Name + "," + r.ForwardName + "," + r.ReverseName);
            List<string> stopLines = new List<string>();
            foreach (Stop stop in r.Stops)
            {
                stopLines.Add(stop.Name + "," + stop.KmFromStart.ToString(CultureInfo.InvariantCulture));
            }
            WriteLines(StopsFileFor(r.Code), stopLines);
        }
        WriteLines(routesFile, lines);
    }

    public void SaveCards(List<Card> cards)
    {
        List<string> lines = new List<string>();
        foreach (Card c in cards)
        {
            lines.Add(c.CardId + "," + c.TypeName + "," + c.HolderName + "," + c.Balance.ToString(CultureInfo.InvariantCulture));
        }
        WriteLines(cardsFile, lines);
    }

    public List<Card> LoadCards()
    {
        List<Card> cards = new List<Card>();
        foreach (string line in ReadLines(cardsFile))
        {
            string[] p = line.Split(',');
            if (p.Length < 4)
            {
                continue;
            }
            if (!decimal.TryParse(p[3], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal balance))
            {
                continue;
            }
            try
            {
                Card card;
                if (p[1] == "Regular")
                {
                    card = new RegularCard(p[0], p[2], balance);
                }
                else if (p[1] == "Discounted")
                {
                    card = new DiscountedCard(p[0], p[2], balance, "Student"); // older files: one discount type only
                }
                else
                {
                    card = new DiscountedCard(p[0], p[2], balance, p[1]);
                }
                cards.Add(card);
            }
            catch (ArgumentException ex)
            {
                AnsiConsole.MarkupLine("[red]The cards file has a bad value: " + Markup.Escape(ex.Message) + "[/]");
            }
        }
        return cards;
    }

    public void SaveTrips(List<Trip> trips)
    {
        List<string> lines = new List<string>();
        foreach (Trip t in trips)
        {
            lines.Add(t.CardId + "," + t.BusPlate + "," + t.RouteCode + "," + t.BoardingStop + "," +
                      t.DestinationStop + "," + t.Direction + "," +
                      t.DistanceKm.ToString(CultureInfo.InvariantCulture) + "," +
                      t.Fare.ToString(CultureInfo.InvariantCulture) + "," +
                      t.TripTime.ToString("o") + "," + t.FareType);
        }
        WriteLines(tripsFile, lines);
    }

    public List<Trip> LoadTrips()
    {
        List<Trip> trips = new List<Trip>();
        foreach (string line in ReadLines(tripsFile))
        {
            string[] p = line.Split(',');
            if (p.Length != 9 && p.Length != 10)
            {
                continue; // skips old-format lines
            }
            if (!double.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double km) ||
                !decimal.TryParse(p[7], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal fare) ||
                !DateTime.TryParse(p[8], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time))
            {
                continue;
            }
            string fareType = "Regular"; // older files have no fare type column
            if (p.Length == 10)
            {
                fareType = p[9];
            }
            trips.Add(new Trip(p[0], p[1], p[2], p[3], p[4], p[5], km, fare, fareType, time));
        }
        return trips;
    }

    public void SaveUsers(List<User> users)
    {
        List<string> lines = new List<string>();
        foreach (User u in users)
        {
            lines.Add(u.Username + "," + u.Password + "," + u.Role + "," + u.FullName + "," + u.Extra + "," + u.Active + "," +
                      u.SecurityQuestion + "," + u.SecurityAnswer);
        }
        WriteLines(usersFile, lines);
    }

    public List<User> LoadUsers()
    {
        List<User> users = new List<User>();
        foreach (string line in ReadLines(usersFile))
        {
            string[] p = line.Split(',');
            if (p.Length != 5 && p.Length != 6 && p.Length != 8)
            {
                continue; // older files have no "active" or security question columns
            }
            User? user = User.Create(p[2], p[0], p[1], p[3], p[4]);
            if (user != null)
            {
                if (p.Length >= 6 && bool.TryParse(p[5], out bool active))
                {
                    user.Active = active;
                }
                if (p.Length == 8)
                {
                    user.SecurityQuestion = p[6];
                    user.SecurityAnswer = p[7];
                }
                users.Add(user);
            }
        }
        return users;
    }

    public void SaveBuses(List<Bus> buses)
    {
        List<string> lines = new List<string>();
        foreach (Bus b in buses)
        {
            lines.Add(b.Plate + "," + b.Model + "," + b.Capacity + "," + b.RouteCode + "," +
                      b.DriverUsername + "," + b.ConductorUsername + "," + b.GoingForward + "," +
                      b.OperatorName + "," + b.OnBoard);
        }
        WriteLines(busesFile, lines);
    }

    public List<Bus> LoadBuses()
    {
        List<Bus> buses = new List<Bus>();
        foreach (string line in ReadLines(busesFile))
        {
            string[] p = line.Split(',');
            if (p.Length < 7 || p.Length > 9)
            {
                continue;
            }
            if (!int.TryParse(p[2], out int capacity) || !bool.TryParse(p[6], out bool forward))
            {
                continue;
            }
            string operatorName = "";
            if (p.Length >= 8)
            {
                operatorName = p[7]; // older files have no operator column
            }
            Bus bus = new Bus(p[0], p[1], capacity, operatorName, p[3], p[4], p[5], forward);
            if (p.Length == 9 && int.TryParse(p[8], out int onBoard))
            {
                bus.OnBoard = onBoard;
            }
            buses.Add(bus);
        }
        return buses;
    }

    public void SaveLoads(List<LoadRecord> loads)
    {
        List<string> lines = new List<string>();
        foreach (LoadRecord l in loads)
        {
            lines.Add(l.CardId + "," + l.Amount.ToString(CultureInfo.InvariantCulture) + "," +
                      l.LoadedBy + "," + l.LoadTime.ToString("o") + "," + l.Method + "," + l.Reference);
        }
        WriteLines(loadsFile, lines);
    }

    public List<LoadRecord> LoadLoads()
    {
        List<LoadRecord> loads = new List<LoadRecord>();
        foreach (string line in ReadLines(loadsFile))
        {
            string[] p = line.Split(',');
            if (p.Length != 4 && p.Length != 6)
            {
                continue; // older files have no payment method columns
            }
            if (!decimal.TryParse(p[1], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal amount) ||
                !DateTime.TryParse(p[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time))
            {
                continue;
            }
            string method = "Cash";
            string reference = "-";
            if (p.Length == 6)
            {
                method = p[4];
                reference = p[5];
            }
            loads.Add(new LoadRecord(p[0], amount, p[2], time, method, reference));
        }
        return loads;
    }

    // announcements.csv: id,audience,postedBy,postedAt,message (the message is last)
    public void SaveAnnouncements(List<Announcement> list)
    {
        List<string> lines = new List<string>();
        foreach (Announcement a in list)
        {
            lines.Add(a.Id + "," + a.Audience + "," + a.PostedBy + "," + a.PostedAt.ToString("o") + "," + a.Message);
        }
        WriteLines(announcementsFile, lines);
    }

    public List<Announcement> LoadAnnouncements()
    {
        List<Announcement> list = new List<Announcement>();
        foreach (string line in ReadLines(announcementsFile))
        {
            string[] p = line.Split(',', 5);
            if (p.Length != 5)
            {
                continue;
            }
            if (!int.TryParse(p[0], out int id) ||
                !DateTime.TryParse(p[3], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time))
            {
                continue;
            }
            list.Add(new Announcement(id, p[1], p[2], time, p[4]));
        }
        return list;
    }

    // reports.csv: id,type,from,busPlate,createdAt,status,reply,message (the message is last)
    public void SaveReports(List<FeedbackReport> list)
    {
        List<string> lines = new List<string>();
        foreach (FeedbackReport r in list)
        {
            lines.Add(r.Id + "," + r.Type + "," + r.FromUsername + "," + r.BusPlate + "," + r.CreatedAt.ToString("o") + "," +
                      r.Status + "," + r.Reply + "," + r.Message);
        }
        WriteLines(reportsFile, lines);
    }

    public List<FeedbackReport> LoadReports()
    {
        List<FeedbackReport> list = new List<FeedbackReport>();
        foreach (string line in ReadLines(reportsFile))
        {
            string[] p = line.Split(',', 8);
            if (p.Length != 8)
            {
                continue;
            }
            if (!int.TryParse(p[0], out int id) ||
                !DateTime.TryParse(p[4], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime time))
            {
                continue;
            }
            list.Add(new FeedbackReport(id, p[1], p[2], p[3], time, p[7], p[5], p[6]));
        }
        return list;
    }

    // activity.csv: time,username,action. A new line is added for every activity.
    public void AppendActivity(DateTime time, string username, string action)
    {
        try
        {
            File.AppendAllText(activityFile, time.ToString("o") + "," + username + "," + action + Environment.NewLine);
        }
        catch (IOException)
        {
            // the log is not important enough to stop the program
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    // Each item: { time, username, action }
    public List<string[]> LoadActivity()
    {
        List<string[]> list = new List<string[]>();
        foreach (string line in ReadLines(activityFile))
        {
            string[] p = line.Split(',', 3);
            if (p.Length == 3)
            {
                list.Add(p);
            }
        }
        return list;
    }

    // BACKUP: copies every .csv data file into backups/backup_<date>_<time>. Returns the folder, or "" if it failed.
    public string Backup()
    {
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "backups",
                                         "backup_" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(folder);
            foreach (string file in Directory.GetFiles(AppContext.BaseDirectory, "*.csv"))
            {
                File.Copy(file, Path.Combine(folder, Path.GetFileName(file)), true);
            }
            return folder;
        }
        catch (IOException ex)
        {
            AnsiConsole.MarkupLine("[red]Backup failed: " + Markup.Escape(ex.Message) + "[/]");
            return "";
        }
        catch (UnauthorizedAccessException ex)
        {
            AnsiConsole.MarkupLine("[red]Backup failed: " + Markup.Escape(ex.Message) + "[/]");
            return "";
        }
    }

    // Names of the backup folders, newest first.
    public List<string> ListBackups()
    {
        List<string> names = new List<string>();
        string folder = Path.Combine(AppContext.BaseDirectory, "backups");
        if (!Directory.Exists(folder))
        {
            return names;
        }
        foreach (string dir in Directory.GetDirectories(folder))
        {
            names.Add(Path.GetFileName(dir));
        }
        return names.OrderByDescending(n => n).ToList();
    }

    // RESTORE: replaces the current .csv data files with the ones in a backup folder.
    public bool Restore(string backupName)
    {
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "backups", backupName);
            foreach (string file in Directory.GetFiles(AppContext.BaseDirectory, "*.csv"))
            {
                File.Delete(file);
            }
            foreach (string file in Directory.GetFiles(folder, "*.csv"))
            {
                File.Copy(file, Path.Combine(AppContext.BaseDirectory, Path.GetFileName(file)), true);
            }
            return true;
        }
        catch (IOException ex)
        {
            AnsiConsole.MarkupLine("[red]Restore failed: " + Markup.Escape(ex.Message) + "[/]");
            return false;
        }
        catch (UnauthorizedAccessException ex)
        {
            AnsiConsole.MarkupLine("[red]Restore failed: " + Markup.Escape(ex.Message) + "[/]");
            return false;
        }
    }

    // fare.csv holds one line: baseFare,baseKm,perExtraKm
    public void SaveFare(FareCalculator calculator)
    {
        List<string> lines = new List<string>();
        lines.Add(calculator.BaseFare.ToString(CultureInfo.InvariantCulture) + "," +
                  calculator.BaseKm.ToString(CultureInfo.InvariantCulture) + "," +
                  calculator.PerExtraKm.ToString(CultureInfo.InvariantCulture));
        WriteLines(fareFile, lines);
    }

    public void LoadFare(FareCalculator calculator)
    {
        string[] lines = ReadLines(fareFile);
        if (lines.Length == 0)
        {
            return; // keep the default rates
        }
        string[] p = lines[0].Split(',');
        if (p.Length != 3)
        {
            return;
        }
        if (decimal.TryParse(p[0], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal baseFare) &&
            double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double baseKm) &&
            decimal.TryParse(p[2], NumberStyles.Number, CultureInfo.InvariantCulture, out decimal perKm))
        {
            try
            {
                calculator.SetRates(baseFare, baseKm, perKm);
            }
            catch (ArgumentException)
            {
                // bad values in the file: keep the default rates
            }
        }
    }

    // Saves a text file (for example a receipt) in a sub-folder of the data folder.
    // Returns the file path, or "" if it failed.
    public string SaveTextFile(string folderName, string fileName, List<string> lines)
    {
        try
        {
            string folder = Path.Combine(AppContext.BaseDirectory, folderName);
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, fileName);
            File.WriteAllLines(file, lines);
            return file;
        }
        catch (IOException ex)
        {
            AnsiConsole.MarkupLine("[red]Could not save " + Markup.Escape(fileName) + ": " + Markup.Escape(ex.Message) + "[/]");
            return "";
        }
        catch (UnauthorizedAccessException ex)
        {
            AnsiConsole.MarkupLine("[red]No permission to save " + Markup.Escape(fileName) + ": " + Markup.Escape(ex.Message) + "[/]");
            return "";
        }
    }
}



//  MAIN SYSTEM (login + one menu per role)

class BusFareSystem
{
    private List<Card> cards = new List<Card>();
    private List<Trip> trips = new List<Trip>();
    private List<User> users = new List<User>();
    private List<Bus> buses = new List<Bus>();
    private List<Route> routes = new List<Route>();
    private List<LoadRecord> loads = new List<LoadRecord>();
    private List<Announcement> announcements = new List<Announcement>();
    private List<FeedbackReport> reports = new List<FeedbackReport>();
    private User? currentUser = null;   // who is logged in (used for the activity log)
    private bool logoutNow = false;     // set after a restore, so the admin is logged out
    private FareCalculator calculator = new FareCalculator();
    private DataStore store;

    public BusFareSystem(DataStore store)
    {
        this.store = store;
    }


    //  Loading, saving, first-run sample data

    public void LoadData()
    {
        routes = store.LoadRoutes();
        cards = store.LoadCards();
        trips = store.LoadTrips();
        users = store.LoadUsers();
        buses = store.LoadBuses();
        loads = store.LoadLoads();
        announcements = store.LoadAnnouncements();
        reports = store.LoadReports();
        store.LoadFare(calculator);

        bool seeded = false;

        if (cards.Count == 0)
        {
            cards.Add(new DiscountedCard("1001", "Ana (Student)", 100m, "Student"));
            cards.Add(new RegularCard("1002", "Ben", 50m));
            cards.Add(new DiscountedCard("1003", "Lola Rosa (Senior)", 150m, "Senior Citizen"));
            cards.Add(new DiscountedCard("1004", "Mark (PWD)", 80m, "PWD"));
            seeded = true;
        }
        if (users.Count == 0)
        {
            users.Add(new Admin("admin", "admin123", "Bus Operator", ""));
            users.Add(new Driver("driver1", "driver123", "Juan Dela Cruz", "N03-12-345678"));
            users.Add(new Driver("driver2", "driver123", "Pedro Santos", "N03-15-987654"));
            users.Add(new Conductor("conductor1", "conductor123", "Maria Reyes", ""));
            users.Add(new Conductor("conductor2", "conductor123", "Jose Ramos", ""));
            users.Add(new Driver("driver3", "driver123", "Ramon Garcia", "N07-18-111222"));
            users.Add(new Driver("driver4", "driver123", "Luis Mendoza", "N07-19-333444"));
            users.Add(new Conductor("conductor3", "conductor123", "Carla Lim", ""));
            users.Add(new Conductor("conductor4", "conductor123", "Noel Tan", ""));
            users.Add(new Driver("driver5", "driver123", "Rico Villanueva", "N07-20-555666"));
            users.Add(new Driver("driver6", "driver123", "Dante Alvarez", "N07-20-777888"));
            users.Add(new Driver("driver7", "driver123", "Felix Navarro", "N03-21-121314"));
            users.Add(new Driver("driver8", "driver123", "Mario Castillo", "N03-21-151617"));
            users.Add(new Conductor("conductor5", "conductor123", "Liza Fernandez", ""));
            users.Add(new Conductor("conductor6", "conductor123", "Rosa Bautista", ""));
            users.Add(new Conductor("conductor7", "conductor123", "Tomas Aquino", ""));
            users.Add(new Conductor("conductor8", "conductor123", "Elena Cruz", ""));
            users.Add(new Driver("driver9", "driver123", "Arnel Dizon", "N03-22-181920"));
            users.Add(new Driver("driver10", "driver123", "Benjie Padilla", "N03-22-212223"));
            users.Add(new Conductor("conductor9", "conductor123", "Grace Tolentino", ""));
            users.Add(new Conductor("conductor10", "conductor123", "Nestor Pascual", ""));
            users.Add(new Driver("driver11", "driver123", "Jomar Flores", "N03-23-242526"));
            users.Add(new Driver("driver12", "driver123", "Reynaldo Ocampo", "N03-23-272829"));
            users.Add(new Conductor("conductor11", "conductor123", "Joy Manalo", ""));
            users.Add(new Conductor("conductor12", "conductor123", "Paolo Sison", ""));
            users.Add(new Commuter("commuter1", "commuter123", "Ana (Student)", "1001"));
            users.Add(new Commuter("commuter2", "commuter123", "Ben", "1002"));
            users.Add(new Commuter("commuter3", "commuter123", "Lola Rosa (Senior)", "1003"));
            users.Add(new Commuter("commuter4", "commuter123", "Mark (PWD)", "1004"));

            // Sample security question for every sample account (answer: cebu)
            foreach (User u in users)
            {
                u.SecurityQuestion = SecurityQuestions[0];
                u.SecurityAnswer = User.CleanAnswer("cebu");
            }

            // Sample announcements and reports (first run only)
            DateTime now = DateTime.Now;
            announcements.Add(new Announcement(1, "All", "admin", now.AddDays(-3),
                "Welcome to the Contactless Bus Fare System! Load your card with any conductor."));
            announcements.Add(new Announcement(2, "Commuters", "admin", now.AddDays(-2),
                "Students / Senior Citizens / PWDs: show your valid ID to get the 20% fare discount."));
            announcements.Add(new Announcement(3, "Staff", "admin", now.AddDays(-1),
                "Drivers: change the bus direction at the terminal so the seat count goes back to 0."));
            reports.Add(new FeedbackReport(1, "Complaint", "commuter1", "FBE 8411", now.AddDays(-2),
                "The bus was very crowded during the morning rush.", "Open", ""));
            reports.Add(new FeedbackReport(2, "Incident", "conductor2", "FBE 8411", now.AddDays(-1),
                "Flat tire near Talisay. About 20 minutes delay.", "Resolved", "Noted. A spare bus was sent."));
            seeded = true;
        }
        if (buses.Count == 0)
        {
            // 12 buses: 3 bus operators on each of the 4 routes.
            // Bus(plate, model, seats, bus operator, route, driver, conductor, going forward)
            // Plates follow the Philippine formats used in Cebu (Region VII): LLL NNNN (new series), LLL NNN (older PUV).

            // BRT route (Il Corso to IT Park via CSBT, Fuente and Ayala)
            buses.Add(new Bus("FAG 6290", "King Long XMQ6127G", 45, "Vallacar Transit (Ceres Urban)", "BRT", "driver1", "conductor1", true));
            buses.Add(new Bus("GBA 4815", "Yutong ZK6108HGA", 40, "CIBUS (Cebu Integrated Transport)", "BRT", "driver11", "conductor11", true));
            buses.Add(new Bus("GCL 9023", "Hino XZU730L", 22, "Beep (Persano Corp.)", "BRT", "driver12", "conductor12", true));

            // SOUTH route (CSBT to Carcar)
            buses.Add(new Bus("FBE 8411", "Yutong ZK6107HA", 45, "Ceres Liner (Vallacar Transit)", "SOUTH", "driver2", "conductor2", true));
            buses.Add(new Bus("YKL 518", "Hino RK1J", 55, "Befel Liner", "SOUTH", "driver5", "conductor5", true));
            buses.Add(new Bus("GXC 892", "Mitsubishi Fuso Fighter", 55, "Dos Hermanos Bus Liner", "SOUTH", "driver6", "conductor6", true));

            // SOUTHWEST route (CSBT to Bato Port via Moalboal)
            buses.Add(new Bus("GCL 6049", "Yutong ZK6119H2", 45, "Ceres Liner (Vallacar Transit)", "SOUTHWEST", "driver3", "conductor3", true));
            buses.Add(new Bus("YKL 289", "Yutong ZK6107H", 45, "Calvo Bus Line", "SOUTHWEST", "driver7", "conductor7", true));
            buses.Add(new Bus("GDF 9315", "Golden Dragon XML6103", 45, "Metrolink Express Liner", "SOUTHWEST", "driver9", "conductor9", true));

            // SOUTHEAST route (CSBT to Bato Port via Oslob)
            buses.Add(new Bus("GBH 3471", "King Long XMQ6119", 45, "Ceres Liner (Vallacar Transit)", "SOUTHEAST", "driver4", "conductor4", true));
            buses.Add(new Bus("GAK 8520", "King Long XMQ6117Y", 45, "Sunrays Bus Lines (Vallacar Transit)", "SOUTHEAST", "driver8", "conductor8", true));
            buses.Add(new Bus("GWD 742", "Mitsubishi Fuso Fighter", 45, "SEPO Bus (JRK South Transport)", "SOUTHEAST", "driver10", "conductor10", true));
            seeded = true;
        }
        if (trips.Count == 0)
        {
            SeedSampleTrips();
            seeded = true;
        }
        if (loads.Count == 0)
        {
            SeedSampleLoads();
            seeded = true;
        }

        if (seeded)
        {
            SaveData();
            Success("First run: sample accounts, cards, buses, trips and load records were created.");
        }
        else
        {
            Dim("Loaded " + users.Count + " account(s), " + buses.Count + " bus(es), " +
                cards.Count + " card(s), " + trips.Count + " trip(s) and " + loads.Count + " load(s).");
        }
    }

    // Creates 20 sample trip records for every month of the last 3 calendar years
    // (this year and the 2 years before it, up to today) so the reports and charts have data.
    private void SeedSampleTrips()
    {
        if (buses.Count == 0)
        {
            return;
        }

        Random random = new Random(2026); // fixed seed: the same sample records every first run
        string[] cardIds = { "1001", "1002", "1003", "1004", "CASH", "CASH" };
        int tripsPerMonth = 20;
        DateTime today = DateTime.Today;
        DateTime month = new DateTime(today.Year - 2, 1, 1);

        while (month <= today)
        {
            // Last day this month that can have trips (today, if it is the current month).
            int lastDay = DateTime.DaysInMonth(month.Year, month.Month);
            if (month.Year == today.Year && month.Month == today.Month)
            {
                lastDay = today.Day;
            }

            int created = 0;
            int attempts = 0;
            while (created < tripsPerMonth && attempts < 1000)
            {
                attempts++;

                Bus bus = buses[random.Next(buses.Count)];
                Route? route = FindRoute(bus.RouteCode);
                if (route == null || route.Stops.Count < 2)
                {
                    continue;
                }

                // Most passengers ride up to 6 stops from where they board.
                int boardingNo = random.Next(1, route.Stops.Count + 1);
                int destinationNo = boardingNo + random.Next(-6, 7);
                if (destinationNo < 1 || destinationNo > route.Stops.Count || destinationNo == boardingNo)
                {
                    continue;
                }

                string cardId = cardIds[random.Next(cardIds.Length)];

                // The fare rule is the card itself. A cash passenger is Regular half of the time,
                // otherwise a Student, Senior Citizen or PWD.
                Card fareRule;
                Card? sampleCard = FindCard(cardId);
                if (cardId != "CASH" && sampleCard != null)
                {
                    fareRule = sampleCard;
                }
                else
                {
                    int roll = random.Next(6);
                    int type = 1;
                    if (roll >= 3)
                    {
                        type = roll - 1; // 3 -> Student, 4 -> Senior Citizen, 5 -> PWD
                    }
                    fareRule = PassengerTypes.Make(type, "CASH", "Sample", 0m);
                }

                Stop boarding = route.Stops[boardingNo - 1];
                Stop destination = route.Stops[destinationNo - 1];
                double distance = route.GetDistance(boarding, destination);
                decimal fare = fareRule.ComputeFare(calculator.ComputeBaseFare(distance));

                DateTime tripTime = month.AddDays(random.Next(0, lastDay))
                                         .AddHours(PickTripHour(random))
                                         .AddMinutes(random.Next(0, 60));
                trips.Add(new Trip(cardId, bus.Plate, route.Code, boarding.Name, destination.Name,
                                   route.DirectionName(destinationNo > boardingNo), distance, fare,
                                   fareRule.TypeName, tripTime));
                created++;
            }

            month = month.AddMonths(1);
        }

        trips = trips.OrderBy(t => t.TripTime).ToList();
    }

    // Picks the hour of a sample trip. Like real Cebu commuting, more people ride in the
    // morning rush (6-8 AM) and the evening rush (5-7 PM) than at midday or late at night.
    private int PickTripHour(Random random)
    {
        //                 5AM 6  7  8  9 10 11 12 1PM 2  3  4  5  6  7  8PM
        int[] weights = { 2, 7, 10, 8, 4, 3, 3, 4, 3, 3, 3, 5, 8, 10, 6, 3 };
        int total = weights.Sum();
        int pick = random.Next(total);
        for (int i = 0; i < weights.Length; i++)
        {
            if (pick < weights[i])
            {
                return 5 + i;
            }
            pick -= weights[i];
        }
        return 12;
    }

    // Creates 4 sample load (cash-in) records for every month of the last 3 calendar years.
    private void SeedSampleLoads()
    {
        Random random = new Random(7); // fixed seed: the same sample records every first run
        string[] cardIds = { "1001", "1002" };
        string[] owners = { "commuter1", "commuter2" };   // commuter1 owns card 1001, commuter2 owns card 1002
        string[] conductorNames = { "conductor1", "conductor2", "conductor5", "conductor11" };
        decimal[] amounts = { 50m, 100m, 200m, 300m, 500m };
        DateTime today = DateTime.Today;
        DateTime month = new DateTime(today.Year - 2, 1, 1);

        while (month <= today)
        {
            int lastDay = DateTime.DaysInMonth(month.Year, month.Month);
            if (month.Year == today.Year && month.Month == today.Month)
            {
                lastDay = today.Day;
            }

            for (int i = 0; i < 4; i++)
            {
                int c = random.Next(cardIds.Length);
                string loadedBy = conductorNames[random.Next(conductorNames.Length)];
                string method = "Cash";
                if (random.Next(3) == 0)
                {
                    loadedBy = owners[c]; // the commuter loaded their own card online in the app
                    string[] onlineMethods = { "GCash", "Maya", "Card" };
                    method = onlineMethods[random.Next(onlineMethods.Length)];
                }
                DateTime time = month.AddDays(random.Next(0, lastDay))
                                     .AddHours(random.Next(6, 20))
                                     .AddMinutes(random.Next(0, 60));
                string reference = "-";
                if (method != "Cash")
                {
                    reference = ReferencePrefix(method) + "-" + time.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" +
                                random.Next(100000, 1000000);
                }
                loads.Add(new LoadRecord(cardIds[c], amounts[random.Next(amounts.Length)], loadedBy, time, method, reference));
            }
            month = month.AddMonths(1);
        }

        loads = loads.OrderBy(l => l.LoadTime).ToList();
    }

    private void SaveData()
    {
        store.SaveUsers(users);
        store.SaveBuses(buses);
        store.SaveCards(cards);
        store.SaveTrips(trips);
        store.SaveLoads(loads);
        store.SaveAnnouncements(announcements);
        store.SaveReports(reports);
    }


    //  Output helpers (Spectre.Console markup)
    //  Always escape text that comes from users or files, because
    //  square brackets have a special meaning in Spectre markup.

    //  Activity log

    // Records what the logged-in user did.
    private void Log(string action)
    {
        string who = "-";
        if (currentUser != null)
        {
            who = currentUser.Username;
        }
        LogAs(who, action);
    }

    private void LogAs(string username, string action)
    {
        store.AppendActivity(DateTime.Now, username.Replace(",", " "), action.Replace(",", ";"));
    }

    private void Say(string message)
    {
        AnsiConsole.MarkupLine(Markup.Escape(message));
    }

    private void Dim(string message)
    {
        AnsiConsole.MarkupLine("[grey]" + Markup.Escape(message) + "[/]");
    }

    private void Success(string message)
    {
        AnsiConsole.MarkupLine("[green]" + Markup.Escape(message) + "[/]");
    }

    private void Fail(string message)
    {
        AnsiConsole.MarkupLine("[red]" + Markup.Escape(message) + "[/]");
    }

    private void Warn(string message)
    {
        AnsiConsole.MarkupLine("[yellow]" + Markup.Escape(message) + "[/]");
    }

    private string Line(string label, string value)
    {
        return "[grey]" + Markup.Escape(label) + ":[/] " + Markup.Escape(value);
    }

    private void ShowBanner()
    {
        FigletText title = new FigletText("BUS FARE");
        title.Color = Color.Yellow;
        AnsiConsole.Write(title);

        Panel panel = new Panel("[bold yellow]Contactless Bus Fare System[/]\n" +
                                "Tap your card to pay. No card yet? Pay cash to the conductor.\n" +
                                "[grey]Tip: type 0 at any question to go back.[/]");
        panel.Border = BoxBorder.Double;
        panel.BorderStyle = new Style(Color.Yellow);
        panel.Expand = false;
        AnsiConsole.Write(panel);
    }

    private void ShowMenuHeader(string title)
    {
        AnsiConsole.WriteLine();
        string color = RoleColor(currentUser);
        Rule rule = new Rule("[bold " + color + "]" + Markup.Escape(title) + "[/]");
        rule.Justification = Justify.Left;
        rule.Style = new Style(Color.Grey);
        AnsiConsole.Write(rule);
    }

    // Each role has its own colour: admin yellow, driver blue, conductor green, commuter aqua.
    private string RoleColor(User? user)
    {
        if (user is Admin) { return "yellow"; }
        if (user is Driver) { return "dodgerblue1"; }
        if (user is Conductor) { return "green"; }
        if (user is Commuter) { return "aqua"; }
        return "cyan";
    }

    // Welcome box shown right after login.
    private void ShowWelcome(User user)
    {
        string color = RoleColor(user);
        Panel panel = new Panel("[bold]Welcome, " + Markup.Escape(user.FullName) + "![/]\n" +
                                "[grey]Logged in as[/] " + Markup.Escape(user.Username) +
                                "  [grey]Role:[/] [bold " + color + "]" + user.Role.ToUpper() + "[/]\n" +
                                "[grey]" + DateTime.Now.ToString("dddd, MMMM dd, yyyy h:mm tt", CultureInfo.InvariantCulture) + "[/]");
        panel.Border = BoxBorder.Rounded;
        panel.BorderStyle = Style.Parse(color);
        panel.Expand = false;
        AnsiConsole.Write(panel);
    }

    // The commuter's card drawn like a real card: card no., holder, type and balance.
    private void ShowCardVisual(Card card)
    {
        string color = "dodgerblue1";
        string typeText = "Regular (full fare)";
        if (card.TypeName == "Student") { color = "green"; }
        if (card.TypeName == "Senior Citizen") { color = "orange1"; }
        if (card.TypeName == "PWD") { color = "mediumpurple"; }
        if (card.TypeName != "Regular") { typeText = card.TypeName + " (20% off)"; }

        string balanceColor = "bold green";
        if (card.Balance < card.ComputeFare(calculator.BaseFare))
        {
            balanceColor = "bold red";
        }

        Panel panel = new Panel(
            "[bold " + color + "]CONTACTLESS BUS CARD[/]\n\n" +
            "[grey]Card no.[/]   [bold]" + Markup.Escape(card.CardId) + "[/]\n" +
            "[grey]Holder[/]     " + Markup.Escape(card.HolderName) + "\n" +
            "[grey]Type[/]       [" + color + "]" + Markup.Escape(typeText) + "[/]\n\n" +
            "[grey]BALANCE[/]    [" + balanceColor + "]" + Money(card.Balance) + "[/]");
        panel.Border = BoxBorder.Double;
        panel.BorderStyle = Style.Parse(color);
        panel.Padding = new Padding(3, 1, 3, 1);
        panel.Expand = false;
        AnsiConsole.Write(panel);

        if (balanceColor == "bold red")
        {
            Warn("Low balance: not enough for the minimum fare of " + Money(card.ComputeFare(calculator.BaseFare)) + ". Please load your card.");
        }
    }

    // How one value looks on the screen receipt: the amount paid or loaded stands out,
    // the change and new balance are bold, and a discount is yellow.
    private string ReceiptValue(string label, string value)
    {
        string safe = Markup.Escape(value);
        if (label == "FARE PAID" || label == "AMOUNT LOADED")
        {
            return "[bold black on green] " + safe + " [/]";
        }
        if (label == "Change" || label == "New balance")
        {
            return "[bold green]" + safe + "[/]";
        }
        if (label == "Discount")
        {
            return "[yellow]" + safe + "[/]";
        }
        if (label == "Receipt no.")
        {
            return "[bold]" + safe + "[/]";
        }
        return safe;
    }

    private void ShowReceipt(string title, List<string> lines)
    {
        Panel panel = new Panel(string.Join("\n", lines));
        panel.Header = new PanelHeader(" " + Markup.Escape(title) + " ", Justify.Center);
        panel.Border = BoxBorder.Double;
        panel.BorderStyle = new Style(Color.Green);
        panel.Expand = false;
        AnsiConsole.Write(panel);
    }

    // RECEIPT
    // printed = true  (conductor): the receipt gets a number, is shown, and is saved as a text file
    //                              in the "receipts" folder (the conductor prints it for the passenger).
    // printed = false (commuter):  only a confirmation is shown on the screen, nothing is saved.
    // Each item is { label, value }. An item with only "-" draws a separator line.
    private void IssueReceipt(string heading, List<string[]> items, string footer, bool printed)
    {
        DateTime now = DateTime.Now;
        string receiptNo = "R" + now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);

        List<string[]> all = new List<string[]>();
        if (printed)
        {
            all.Add(new string[] { "Receipt no.", receiptNo });
        }
        all.Add(new string[] { "Date/Time", now.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture) });
        all.Add(new string[] { "-" });
        all.AddRange(items);

        int labelWidth = 0;
        foreach (string[] item in all)
        {
            if (item.Length == 2 && item[0].Length > labelWidth)
            {
                labelWidth = item[0].Length;
            }
        }

        int width = 42;
        string thick = new string('=', width);
        string thin = new string('-', width);

        List<string> fileLines = new List<string>();
        List<string> screenLines = new List<string>();
        screenLines.Add(CenterText("[bold yellow]CONTACTLESS BUS FARE SYSTEM[/]", width + 16));
        screenLines.Add(CenterText("[bold]" + Markup.Escape(heading.ToUpper()) + "[/]", width + 9));
        screenLines.Add("[grey]" + new string('═', width) + "[/]");
        fileLines.Add(thick);
        fileLines.Add(CenterText("CONTACTLESS BUS FARE SYSTEM", width));
        fileLines.Add(CenterText(heading.ToUpper(), width));
        fileLines.Add(thick);
        foreach (string[] item in all)
        {
            if (item.Length < 2)
            {
                fileLines.Add(thin);
                screenLines.Add("[grey]" + new string('─', width) + "[/]");
            }
            else
            {
                fileLines.Add(item[0].PadRight(labelWidth) + " : " + item[1]);
                screenLines.Add("[grey]" + Markup.Escape(item[0].PadRight(labelWidth)) + " :[/] " + ReceiptValue(item[0], item[1]));
            }
        }
        fileLines.Add(thick);
        fileLines.Add(CenterText(footer, width));
        fileLines.Add(thick);
        screenLines.Add("[grey]" + new string('═', width) + "[/]");
        screenLines.Add(CenterText("[bold green]" + Markup.Escape(footer) + "[/]", width + 15));

        AnsiConsole.WriteLine();
        ShowReceipt(heading, screenLines);

        if (printed)
        {
            string path = store.SaveTextFile("receipts", receiptNo + ".txt", fileLines);
            if (path != "")
            {
                Success("Receipt " + receiptNo + " printed (saved to: " + path + ")");
            }
        }
    }

    private string CenterText(string text, int width)
    {
        if (text.Length >= width)
        {
            return text;
        }
        return new string(' ', (width - text.Length) / 2) + text;
    }

    // The fare lines of a receipt: fare type, base fare, discount (if any) and the fare paid.
    private void AddFareLines(List<string[]> items, string fareType, decimal baseFare, decimal fare)
    {
        if (fare < baseFare)
        {
            items.Add(new string[] { "Fare type", fareType + " (20% off)" });
            items.Add(new string[] { "Regular fare", Money(baseFare) });
            items.Add(new string[] { "Discount", "-" + Money(baseFare - fare) });
        }
        else
        {
            items.Add(new string[] { "Fare type", fareType });
        }
        items.Add(new string[] { "FARE PAID", Money(fare) });
    }

    private void ClearScreen()
    {
        try
        {
            AnsiConsole.Clear();
        }
        catch (IOException)
        {
            // The console cannot be cleared (for example, when output is redirected).
        }
    }

    // Shown after every feature so the user reads the result, then goes back.
    private void WaitForBack()
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[grey]Press any key to go back...[/]");
        try
        {
            Console.ReadKey(true);
        }
        catch (InvalidOperationException)
        {
            // Input is redirected, so there is no key to wait for.
        }
        ClearScreen();
    }


    //  Input helpers

    // Arrow-key menu for a role. "Logout" (or the label you give) is added at the bottom and returns 0.
    // The other items return their position: 1, 2, 3, ...
    private int ChooseMenu(string[] items, string lastChoice = "Logout")
    {
        List<string> choices = new List<string>(items);
        choices.Add(lastChoice);

        SelectionPrompt<string> menu = new SelectionPrompt<string>();
        menu.Title = "[bold]Choose an option[/]";
        menu.PageSize = 15;
        menu.HighlightStyle = new Style(Color.Yellow);
        menu.AddChoices(choices);

        string picked = AnsiConsole.Prompt(menu);
        int index = choices.IndexOf(picked);
        if (index == choices.Count - 1)
        {
            return 0;
        }
        return index + 1;
    }

    // Arrow-key choice inside a feature. "Back" is added at the bottom and cancels the feature.
    // Returns the position of the chosen option: 1, 2, 3, ...
    private int ChooseOption(string title, string[] options)
    {
        List<string> choices = new List<string>(options);
        choices.Add("Back");

        SelectionPrompt<string> menu = new SelectionPrompt<string>();
        menu.Title = "[bold]" + Markup.Escape(title) + "[/]";
        menu.HighlightStyle = new Style(Color.Yellow);
        menu.AddChoices(choices);

        string picked = AnsiConsole.Prompt(menu);
        int index = choices.IndexOf(picked);
        if (index == choices.Count - 1)
        {
            throw new OperationCanceledException();
        }
        return index + 1;
    }

    // One question on the console. Typing 0 means "back" (checked by the callers).
    private string AskLine(string prompt, bool secret)
    {
        string label = "[bold]" + Markup.Escape(prompt) + "[/] [grey](0 = back)[/]:";

        TextPrompt<string> textPrompt = new TextPrompt<string>(label);
        textPrompt.AllowEmpty = true;
        textPrompt.IsSecret = secret;
        return AnsiConsole.Prompt(textPrompt);
    }

    private bool IsCancel(string text)
    {
        string t = text.Trim();
        return t == "0" || t.Equals("cancel", StringComparison.OrdinalIgnoreCase);
    }

    private string ReadText(string prompt)
    {
        string text = AskLine(prompt, false).Trim();
        if (IsCancel(text))
        {
            throw new OperationCanceledException();
        }
        return text;
    }

    // Same as ReadText, but the typed characters are hidden (shown as *).
    private string ReadPassword(string prompt)
    {
        string text = AskLine(prompt, true).Trim();
        if (IsCancel(text))
        {
            throw new OperationCanceledException();
        }
        return text;
    }

    private string ReadSafeText(string prompt)
    {
        return ReadText(prompt).Replace(",", " ");
    }

    private int ReadInt(string prompt, int min, int max)
    {
        while (true)
        {
            string text = ReadText(prompt);
            if (int.TryParse(text, out int value) && value >= min && value <= max)
            {
                return value;
            }
            Fail("Please enter a number from " + min + " to " + max + ".");
        }
    }

    private decimal ReadAmount(string prompt)
    {
        while (true)
        {
            string text = ReadText(prompt);
            if (decimal.TryParse(text, out decimal value))
            {
                return value;
            }
            Fail("Please enter a valid amount (example: 50 or 50.00).");
        }
    }

    private DateTime ReadDate(string prompt, string format, DateTime defaultValue)
    {
        while (true)
        {
            string text = ReadText(prompt);
            if (text == "")
            {
                return defaultValue;
            }
            if (DateTime.TryParseExact(text, format, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, out DateTime date))
            {
                return date;
            }
            Fail("Invalid format. Use: " + format);
        }
    }

    // Yes / No question with the arrow keys. Choosing "No" does not cancel the feature.
    private bool AskYesNo(string question)
    {
        SelectionPrompt<string> prompt = new SelectionPrompt<string>();
        prompt.Title = "[bold]" + Markup.Escape(question) + "[/]";
        prompt.HighlightStyle = new Style(Color.Yellow);
        prompt.AddChoices(new string[] { "No", "Yes" });
        return AnsiConsole.Prompt(prompt) == "Yes";
    }

    // Reads a distance in km that must be more than "moreThan".
    private double ReadKm(string prompt, double moreThan)
    {
        while (true)
        {
            string text = ReadText(prompt);
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double km) && km > moreThan)
            {
                return Math.Round(km, 2);
            }
            Fail("Please enter a distance more than " + Km(moreThan) + " km (example: 12.5).");
        }
    }

    private string Money(decimal amount)
    {
        return "P" + amount.ToString("F2", CultureInfo.InvariantCulture);
    }

    private string Km(double km)
    {
        return km.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private string Num(double value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }


    //  Finders

    private Card? FindCard(string cardId)
    {
        foreach (Card c in cards)
        {
            if (c.CardId.Equals(cardId, StringComparison.OrdinalIgnoreCase))
            {
                return c;
            }
        }
        return null;
    }

    private User? FindUser(string username)
    {
        foreach (User u in users)
        {
            if (u.Username.Equals(username, StringComparison.OrdinalIgnoreCase))
            {
                return u;
            }
        }
        return null;
    }

    private Route? FindRoute(string code)
    {
        foreach (Route r in routes)
        {
            if (r.Code.Equals(code, StringComparison.OrdinalIgnoreCase))
            {
                return r;
            }
        }
        return null;
    }

    private Bus? FindBusByPlate(string plate)
    {
        foreach (Bus b in buses)
        {
            if (b.Plate.Equals(plate, StringComparison.OrdinalIgnoreCase))
            {
                return b;
            }
        }
        return null;
    }

    private Bus? FindBusOf(User user)
    {
        foreach (Bus b in buses)
        {
            if (b.DriverUsername == user.Username || b.ConductorUsername == user.Username)
            {
                return b;
            }
        }
        return null;
    }

    private string NameOf(string username)
    {
        if (username == "")
        {
            return "Unassigned";
        }
        User? u = FindUser(username);
        if (u == null)
        {
            return "Unassigned";
        }
        return u.FullName;
    }

    private string NextCardId()
    {
        int max = 1000;
        foreach (Card c in cards)
        {
            if (int.TryParse(c.CardId, out int id) && id > max)
            {
                max = id;
            }
        }
        return (max + 1).ToString();
    }

    private Card CreateCard(string holder, int type, decimal startingBalance)
    {
        // type: 1 = Regular, 2 = Student, 3 = Senior Citizen, 4 = PWD
        Card card = PassengerTypes.Make(type, NextCardId(), holder, startingBalance);
        cards.Add(card);
        return card;
    }


    //  Table displays

    private void ShowStops(Route route)
    {
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < route.Stops.Count; i++)
        {
            rows.Add(new string[] { (i + 1).ToString(), route.Stops[i].Name, Km(route.Stops[i].KmFromStart) });
        }
        TableView.Show("Stops on " + route.Name, new string[] { "#", "Stop", "Km from start" }, rows);
    }

    private void ShowRoutes()
    {
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < routes.Count; i++)
        {
            Route r = routes[i];
            string first = "-";
            string last = "-";
            if (r.Stops.Count > 0)
            {
                first = r.Stops[0].Name;
                last = r.Stops[r.Stops.Count - 1].Name;
            }
            rows.Add(new string[] { (i + 1).ToString(), r.Code, r.Name, first + " <-> " + last,
                                    r.Stops.Count.ToString(), Km(r.TotalKm) });
        }
        TableView.Show("Routes", new string[] { "#", "Code", "Route name", "Terminals", "Stops", "Length (km)" }, rows);
    }

    private void ShowCardsTable(List<Card> list)
    {
        List<string[]> rows = new List<string[]>();
        foreach (Card c in list)
        {
            rows.Add(new string[] { c.CardId, c.HolderName, c.TypeName, Money(c.Balance) });
        }
        TableView.Show("Cards", new string[] { "Card ID", "Holder", "Type", "Balance" }, rows);
    }

    private string OperatorOf(Bus bus)
    {
        if (bus.OperatorName == "")
        {
            return "-";
        }
        return bus.OperatorName;
    }

    // Shows all buses. If onlyRouteCode is given, only the buses of that route are shown.
    private void ShowBusesTable(string onlyRouteCode = "")
    {
        List<string[]> rows = new List<string[]>();
        int n = 0;
        foreach (Bus b in buses)
        {
            if (onlyRouteCode != "" && b.RouteCode != onlyRouteCode)
            {
                continue;
            }
            n++;
            Route? r = FindRoute(b.RouteCode);
            string routeText = "-";
            string dirText = "-";
            if (r != null)
            {
                routeText = r.Code;
                dirText = r.DirectionName(b.GoingForward) + " to " + r.Terminal(b.GoingForward);
            }
            rows.Add(new string[] { n.ToString(), b.Plate, b.Model, b.Capacity.ToString(), b.OnBoard.ToString(), OperatorOf(b),
                                    routeText, NameOf(b.DriverUsername), NameOf(b.ConductorUsername), dirText });
        }

        string title = "Buses";
        if (onlyRouteCode != "")
        {
            title = "Buses on route " + onlyRouteCode;
        }
        TableView.Show(title, new string[] { "#", "Plate", "Model", "Seats", "On board", "Bus operator", "Route", "Driver", "Conductor", "Now heading" }, rows);
    }

    private void ShowBusDetails(Bus bus)
    {
        Route? route = FindRoute(bus.RouteCode);

        List<string[]> busRows = new List<string[]>();
        busRows.Add(new string[] { bus.Plate, bus.Model, bus.Capacity.ToString(), bus.OnBoard + "/" + bus.Capacity, OperatorOf(bus) });
        TableView.Show("Bus Details", new string[] { "Plate", "Model", "Seats", "On board (this trip)", "Bus operator" }, busRows);

        User? driver = FindUser(bus.DriverUsername);
        User? conductor = FindUser(bus.ConductorUsername);

        string driverName = "Unassigned";
        string driverUser = "-";
        string license = "-";
        if (driver != null)
        {
            driverName = driver.FullName;
            driverUser = driver.Username;
        }
        if (driver is Driver d)
        {
            license = d.LicenseNo;
        }

        string conductorName = "Unassigned";
        string conductorUser = "-";
        if (conductor != null)
        {
            conductorName = conductor.FullName;
            conductorUser = conductor.Username;
        }

        List<string[]> crewRows = new List<string[]>();
        crewRows.Add(new string[] { "Driver", driverName, driverUser, license });
        crewRows.Add(new string[] { "Conductor", conductorName, conductorUser, "-" });
        TableView.Show("Crew", new string[] { "Role", "Name", "Username", "License no." }, crewRows);

        if (route == null)
        {
            Warn("No route assigned to this bus.");
            return;
        }

        List<string[]> routeRows = new List<string[]>();
        routeRows.Add(new string[] { route.Code, route.Name,
                                     route.DirectionName(bus.GoingForward) + " to " + route.Terminal(bus.GoingForward),
                                     route.Stops.Count.ToString(), Km(route.TotalKm) });
        TableView.Show("Route Details", new string[] { "Code", "Route", "Now heading", "Stops", "Length (km)" }, routeRows);
        ShowStops(route);
    }

    private List<string[]> TripRows(List<Trip> list, bool showCard)
    {
        List<string[]> rows = new List<string[]>();
        int n = 0;
        foreach (Trip t in list)
        {
            n++;
            if (showCard)
            {
                rows.Add(new string[] { n.ToString(), t.TripTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture), t.CardId, t.BusPlate,
                                        t.BoardingStop, t.DestinationStop, t.Direction, Km(t.DistanceKm), Money(t.Fare) });
            }
            else
            {
                rows.Add(new string[] { n.ToString(), t.TripTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture), t.BusPlate, t.RouteCode,
                                        t.BoardingStop, t.DestinationStop, t.Direction, Km(t.DistanceKm), Money(t.Fare) });
            }
        }
        return rows;
    }

    private void ShowTripTable(string title, List<Trip> list, bool showCard)
    {
        string[] headers;
        if (showCard)
        {
            headers = new string[] { "#", "Date/Time", "Card", "Bus", "From", "To", "Direction", "Km", "Fare" };
        }
        else
        {
            headers = new string[] { "#", "Date/Time", "Bus", "Route", "From", "To", "Direction", "Km", "Fare" };
        }
        ShowPaged(title, headers, TripRows(list, showCard));
    }

    // Shows a long table one page at a time (20 rows per page) with Next / Previous / Done.
    // A short table (20 rows or less) is shown in one go, without page buttons.
    private void ShowPaged(string title, string[] headers, List<string[]> rows)
    {
        int pageSize = 20;
        int pageCount = Math.Max(1, (rows.Count + pageSize - 1) / pageSize);
        int page = 0;

        while (true)
        {
            List<string[]> pageRows = rows.Skip(page * pageSize).Take(pageSize).ToList();
            string pageTitle = title;
            if (pageCount > 1)
            {
                pageTitle = title + " (page " + (page + 1) + " of " + pageCount + ")";
            }
            TableView.Show(pageTitle, headers, pageRows);
            if (pageCount <= 1)
            {
                return;
            }

            int first = page * pageSize + 1;
            int last = page * pageSize + pageRows.Count;
            Dim(" Showing " + first + "-" + last + " of " + rows.Count);

            List<string> choices = new List<string>();
            if (page < pageCount - 1)
            {
                choices.Add("Next page");
            }
            if (page > 0)
            {
                choices.Add("Previous page");
            }
            choices.Add("Done");

            SelectionPrompt<string> prompt = new SelectionPrompt<string>();
            prompt.HighlightStyle = new Style(Color.Yellow);
            prompt.AddChoices(choices);
            string picked = AnsiConsole.Prompt(prompt);
            if (picked == "Done")
            {
                return;
            }
            if (picked == "Next page")
            {
                page++;
            }
            else
            {
                page--;
            }
            ClearScreen();
        }
    }


    //  Shared actions used by several roles

    // Loads money onto a card and records it as a cash-in. loadedBy = username of who loaded it.
    // Loads money onto a card and records it as a cash-in. loadedBy = username of who loaded it.
    // atConductor = true:  the passenger pays CASH to the conductor, and a receipt is printed.
    // atConductor = false: the commuter loads ONLINE in the app and pays with GCash, Maya or a bank card.
    private void DoLoadBalance(Card card, string loadedBy, bool atConductor)
    {
        decimal amount = ReadAmount("Amount to load (P)");
        if (amount <= 0)
        {
            Fail("Load amount must be more than zero.");
            return;
        }

        string method = "Cash";
        string reference = "-";
        if (!atConductor)
        {
            string[]? payment = PayOnline(amount);
            if (payment == null)
            {
                return; // the online payment was not completed, so nothing is loaded
            }
            method = payment[0];
            reference = payment[1];
        }

        try
        {
            card.LoadBalance(amount);
            loads.Add(new LoadRecord(card.CardId, amount, loadedBy, DateTime.Now, method, reference));
            SaveData();
            Log("Loaded " + Money(amount) + " to card " + card.CardId + " (" + method + ")");
            Success("Loaded " + Money(amount) + ". New balance: " + Money(card.Balance));

            List<string[]> items = new List<string[]>();
            items.Add(new string[] { "Card", card.CardId + " (" + card.TypeName + ")" });
            items.Add(new string[] { "Card holder", card.HolderName });
            items.Add(new string[] { "-" });
            items.Add(new string[] { "Previous balance", Money(card.Balance - amount) });
            items.Add(new string[] { "AMOUNT LOADED", Money(amount) });
            items.Add(new string[] { "New balance", Money(card.Balance) });
            items.Add(new string[] { "-" });
            items.Add(new string[] { "Paid with", method });
            if (reference != "-")
            {
                items.Add(new string[] { "Reference no.", reference });
            }
            items.Add(new string[] { "Loaded by", PersonName(loadedBy) });
            if (atConductor)
            {
                IssueReceipt("Load Receipt", items, "Thank you for loading!", true);
            }
            else
            {
                IssueReceipt("Load Successful", items, "Thank you for loading!", false);
            }
        }
        catch (ArgumentException ex)
        {
            Fail(ex.Message);
        }
    }

    private string ReferencePrefix(string method)
    {
        if (method == "GCash")
        {
            return "GC";
        }
        if (method == "Maya")
        {
            return "MY";
        }
        return "CD";
    }

    // ONLINE PAYMENT (SIMULATED)
    // A real app sends the payment to a payment gateway (for example PayMongo or Xendit). The gateway opens
    // GCash, Maya or the bank, the user confirms with a one-time code (OTP), and the gateway sends back
    // a reference number. Here the same steps are simulated - no real money is moved.
    // Returns { method, reference no. }, or null if the payment was not completed.
    private string[]? PayOnline(decimal amount)
    {
        int pick = ChooseOption("Pay " + Money(amount) + " with", new string[] { "GCash", "Maya", "Debit / credit card" });
        string method;
        string sentTo;

        if (pick == 3)
        {
            method = "Card";
            string number;
            while (true)
            {
                number = ReadText("Card number (16 digits)").Replace(" ", "").Replace("-", "");
                if (number.Length == 16 && number.All(char.IsDigit))
                {
                    break;
                }
                Fail("Please enter the 16 digits of the card.");
            }
            Dim("Card: **** **** **** " + number.Substring(12));
            sentTo = "the mobile number registered with your bank";
        }
        else
        {
            method = "GCash";
            if (pick == 2)
            {
                method = "Maya";
            }
            string mobile;
            while (true)
            {
                mobile = ReadText(method + " mobile number (09XXXXXXXXX)").Replace(" ", "");
                if (mobile.Length == 11 && mobile.StartsWith("09") && mobile.All(char.IsDigit))
                {
                    break;
                }
                Fail("Please enter an 11-digit mobile number that starts with 09.");
            }
            sentTo = mobile;
        }

        // One-time code (OTP). In a real app it arrives by SMS; here it is shown on the screen for the demo.
        Random random = new Random();
        string otp = random.Next(100000, 1000000).ToString();
        AnsiConsole.MarkupLine("[grey]A 6-digit code (OTP) was sent to " + Markup.Escape(sentTo) + ".[/]");
        AnsiConsole.MarkupLine("[grey](Demo only - the code is [/][bold yellow]" + otp + "[/][grey])[/]");

        for (int attempt = 1; attempt <= 3; attempt++)
        {
            string typed = ReadText("Enter the 6-digit code");
            if (typed == otp)
            {
                string reference = ReferencePrefix(method) + "-" +
                                   DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + "-" +
                                   random.Next(100000, 1000000);
                Success(method + " payment of " + Money(amount) + " approved. Reference no.: " + reference);
                return new string[] { method, reference };
            }
            Fail("Wrong code.");
        }
        Fail("Payment cancelled: too many wrong codes. Nothing was charged.");
        return null;
    }

    // CARD PAYMENT on the bus: the conductor enters the boarding stop and destination,
    // the passenger taps their card on the conductor's reader, and a receipt is printed.
    private void ProcessTap(Card card, Route route, Bus bus)
    {
        if (route.Stops.Count < 2)
        {
            Fail("This route has no stops. Tap rejected.");
            return;
        }

        ShowStops(route);
        int boardingNo = ReadInt("Boarding stop number", 1, route.Stops.Count);
        int destinationNo = ReadInt("Destination stop number", 1, route.Stops.Count);
        if (boardingNo == destinationNo)
        {
            Fail("Boarding and destination cannot be the same stop. Tap rejected.");
            return;
        }

        bool tripIsForward = destinationNo > boardingNo;
        if (bus.GoingForward != tripIsForward)
        {
            Warn("Note: bus " + bus.Plate + " is heading " + route.DirectionName(bus.GoingForward) +
                 ", but this trip goes " + route.DirectionName(tripIsForward) + ".");
        }
        if (bus.OnBoard >= bus.Capacity)
        {
            Fail("Bus " + bus.Plate + " is full (" + bus.Capacity + " seats). Tap rejected. Please wait for the next bus.");
            return;
        }

        Stop boarding = route.Stops[boardingNo - 1];
        Stop destination = route.Stops[destinationNo - 1];
        double distance = route.GetDistance(boarding, destination);
        decimal baseFare = calculator.ComputeBaseFare(distance);
        decimal fare = card.ComputeFare(baseFare);

        try
        {
            card.Deduct(fare);
        }
        catch (InvalidOperationException ex)
        {
            Fail("Tap rejected: " + ex.Message + " Fare is " + Money(fare) + ", balance is " + Money(card.Balance) + ". Please load.");
            return;
        }

        string direction = route.DirectionName(tripIsForward);
        Log("Card " + card.CardId + " paid " + Money(fare) + " on bus " + bus.Plate);
        trips.Add(new Trip(card.CardId, bus.Plate, route.Code, boarding.Name, destination.Name,
                           direction, distance, fare, card.TypeName));
        bus.OnBoard++;
        SaveData();

        List<string[]> items = new List<string[]>();
        items.Add(new string[] { "Bus", bus.Plate + " (" + OperatorOf(bus) + ")" });
        items.Add(new string[] { "Route", route.Name });
        items.Add(new string[] { "From", boarding.Name });
        items.Add(new string[] { "To", destination.Name });
        items.Add(new string[] { "Direction", direction });
        items.Add(new string[] { "Distance", Km(distance) + " km" });
        items.Add(new string[] { "-" });
        AddFareLines(items, card.TypeName, baseFare, fare);
        items.Add(new string[] { "-" });
        items.Add(new string[] { "Paid by", "Card " + card.CardId + " (" + card.HolderName + ")" });
        items.Add(new string[] { "Previous balance", Money(card.Balance + fare) });
        items.Add(new string[] { "New balance", Money(card.Balance) });
        IssueReceipt("Fare Receipt - Card", items, "Thank you. Have a safe trip!", true);

        // Low-balance warning: the card cannot pay even the minimum fare anymore.
        if (card.Balance < card.ComputeFare(calculator.BaseFare))
        {
            Warn("Low balance: " + Money(card.Balance) + " is not enough for the minimum fare of " +
                 Money(card.ComputeFare(calculator.BaseFare)) + ". Please load your card.");
        }
    }

    private void ShowBusSalesToday(Bus bus)
    {
        List<Trip> today = trips.Where(t => t.BusPlate == bus.Plate && t.TripTime.Date == DateTime.Today).ToList();
        ShowTripTable("Today's passengers on " + bus.Plate, today, true);
        AnsiConsole.MarkupLine("\n Passengers today: [bold]" + today.Count + "[/]    Sales today: [bold green]" +
                               Money(today.Sum(t => t.Fare)) + "[/]");
    }

    // DRIVER RECORDS: every trip record of one bus (newest first, in pages) and a summary per year.
    private void ShowBusRecords(Bus bus)
    {
        List<Trip> all = trips.Where(t => t.BusPlate == bus.Plate).OrderByDescending(t => t.TripTime).ToList();
        ShowTripTable("Trip records of " + bus.Plate + " (newest first)", all, true);

        List<string[]> yearRows = new List<string[]>();
        foreach (var g in all.GroupBy(t => t.TripTime.Year).OrderBy(g => g.Key))
        {
            yearRows.Add(new string[] { g.Key.ToString(), g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
        }
        TableView.Show("Records per year", new string[] { "Year", "Trips", "Sales" }, yearRows);

        AnsiConsole.MarkupLine("\n Total records: [bold]" + all.Count + "[/]    Total sales: [bold green]" +
                               Money(all.Sum(t => t.Fare)) + "[/]");
    }

    // Questions for "Forgot password" (no commas, because they are saved in users.csv).
    private static readonly string[] SecurityQuestions =
    {
        "In what city were you born?",
        "What is the name of your first pet?",
        "What is your mother's maiden name?",
        "What was the name of your elementary school?",
        "What is your favorite food?"
    };

    // Asks the user to choose a security question and type the answer. Returns { question, answer }.
    private string[] AskSecurityQuestion()
    {
        int pick = ChooseOption("Security question (used if you forget your password)", SecurityQuestions);
        string answer = "";
        while (answer == "")
        {
            answer = ReadSafeText("Your answer");
            if (answer == "")
            {
                Fail("The answer cannot be empty.");
            }
        }
        return new string[] { SecurityQuestions[pick - 1], answer };
    }

    // Puts a new User object (with the new password) in place of the old one, keeping its other settings.
    private User? ReplaceUser(User user, string newPassword)
    {
        int index = users.IndexOf(user);
        User? updated = User.Create(user.Role, user.Username, newPassword, user.FullName, user.Extra);
        if (updated == null || index < 0)
        {
            return null;
        }
        updated.CopySettingsFrom(user);
        users[index] = updated;
        return updated;
    }

    private void ChangePasswordFor(User user)
    {
        ShowMenuHeader("Change Password / Security Question");
        string current = "not set yet";
        if (user.SecurityQuestion != "")
        {
            current = user.SecurityQuestion;
        }
        Dim("Your security question: " + current);
        int choice = ChooseOption("What do you want to change?", new string[] { "Password", "Security question" });

        string oldPass = ReadPassword("Current password");
        if (!user.CheckPassword(oldPass))
        {
            Fail("Wrong current password.");
            return;
        }

        if (choice == 1)
        {
            string newPass = ReadPassword("New password (min 4 characters)");
            if (newPass.Length < 4 || newPass.Contains(','))
            {
                Fail("Password too short or contains a comma.");
                return;
            }
            if (ReplaceUser(user, newPass) != null)
            {
                SaveData();
                Log("Changed own password");
                Success("Password changed. Please log in again next time.");
            }
        }
        else
        {
            string[] security = AskSecurityQuestion();
            user.SecurityQuestion = security[0];
            user.SecurityAnswer = User.CleanAnswer(security[1]);
            SaveData();
            Log("Changed own security question");
            Success("Security question saved. You can now use 'Forgot password' on the start screen.");
        }
    }

    // FORGOT PASSWORD: the user answers their security question, then sets a new password.
    // Accounts without a security question have to ask the admin to reset the password.
    private void ForgotPassword()
    {
        ShowMenuHeader("Forgot Password");
        string username = ReadText("Username");
        User? user = FindUser(username);
        if (user == null)
        {
            Fail("Account not found.");
            return;
        }
        if (!user.Active)
        {
            Fail("This account is deactivated. Please contact the admin.");
            return;
        }
        if (user.SecurityQuestion == "")
        {
            Fail("This account has no security question. Please ask the admin to reset your password.");
            return;
        }

        AnsiConsole.MarkupLine("[bold]Security question:[/] " + Markup.Escape(user.SecurityQuestion));
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            string answer = ReadText("Your answer");
            if (!user.CheckAnswer(answer))
            {
                Fail("Wrong answer.");
                continue;
            }

            string newPass = ReadPassword("New password (min 4 characters)");
            string again = ReadPassword("Type the new password again");
            if (newPass.Length < 4 || newPass.Contains(','))
            {
                Fail("Password too short or contains a comma.");
                return;
            }
            if (newPass != again)
            {
                Fail("The two passwords are not the same.");
                return;
            }
            if (ReplaceUser(user, newPass) != null)
            {
                SaveData();
                LogAs(user.Username, "Reset own password with the security question");
                Success("Password changed. You can now log in with your new password.");
            }
            return;
        }
        LogAs(user.Username, "Failed to answer the security question 3 times");
        Fail("Too many wrong answers. Please ask the admin to reset your password.");
    }


    //  Start screen: login / sign up

    public void Run()
    {
        ShowBanner();
        bool running = true;
        while (running)
        {
            AnsiConsole.WriteLine();
            SelectionPrompt<string> startMenu = new SelectionPrompt<string>();
            startMenu.Title = "[bold]What would you like to do?[/]";
            startMenu.HighlightStyle = new Style(Color.Yellow);
            startMenu.AddChoices(new string[] { "Login", "Sign up as Commuter", "Forgot password", "Exit" });
            string choice = AnsiConsole.Prompt(startMenu);

            try
            {
                switch (choice)
                {
                    case "Login":
                        {
                            User? user = Login();
                            if (user != null)
                            {
                                currentUser = user;
                                Log("Logged in");
                                ClearScreen();
                                ShowWelcome(user);
                                ShowLatestAnnouncements(user);
                                if (user.SecurityQuestion == "")
                                {
                                    Dim("Tip: set a security question in 'Change password / security question' so you can reset your password yourself.");
                                }
                                OpenMenuFor(user);
                                Log("Logged out");
                                currentUser = null;
                                logoutNow = false;
                                ClearScreen();
                                ShowBanner();
                                Dim("You have been logged out.");
                            }
                            break;
                        }
                    case "Sign up as Commuter":
                        SignUpCommuter();
                        break;
                    case "Forgot password":
                        ForgotPassword();
                        break;
                    case "Exit":
                        running = false;
                        break;
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                ShowBanner();
                Warn("Cancelled. Back to the main screen.");
            }
        }
        AnsiConsole.MarkupLine("[bold yellow]Thank you. Goodbye![/]");
    }

    private User? Login()
    {
        ShowMenuHeader("Login");
        for (int attempt = 1; attempt <= 3; attempt++)
        {
            string username = ReadText("Username");
            string password = ReadPassword("Password");
            User? user = FindUser(username);
            if (user != null && user.CheckPassword(password))
            {
                if (!user.Active)
                {
                    Fail("This account is deactivated.");
                    LogAs(user.Username, "Tried to log in to a deactivated account");
                    if (AskYesNo("Send a request to the admin to reactivate your account?"))
                    {
                        RequestReactivation(user);
                    }
                    return null;
                }
                return user;
            }
            Fail("Wrong username or password.");
            Dim("Forgot your password? Choose 'Forgot password' on the start screen.");
            LogAs(username, "Failed login attempt");
        }
        Fail("Too many failed attempts.");
        return null;
    }

    // REACTIVATION REQUEST: a deactivated user asks the admin to activate their account again.
    // The request is saved in reports.csv (type "Reactivation request"), so the admin sees it
    // under "Feedback and incident reports". Only one open request per account is allowed.
    private void RequestReactivation(User user)
    {
        bool alreadyAsked = reports.Any(r => r.Type == "Reactivation request" &&
                                             r.FromUsername == user.Username && r.Status == "Open");
        if (alreadyAsked)
        {
            Warn("You already sent a request. Please wait for the admin to review it.");
            return;
        }

        string reason = ReadSafeText("Reason for the request (Enter = no reason)");
        if (reason == "")
        {
            reason = "Please reactivate my account.";
        }

        int id = 1;
        if (reports.Count > 0)
        {
            id = reports.Max(r => r.Id) + 1;
        }
        reports.Add(new FeedbackReport(id, "Reactivation request", user.Username, "-", DateTime.Now, reason, "Open", ""));
        SaveData();
        LogAs(user.Username, "Sent reactivation request #" + id);
        Success("Request #" + id + " sent to the admin. Try logging in again after the admin reviews it.");
    }

    private void SignUpCommuter()
    {
        ShowMenuHeader("Commuter Sign Up");
        string username = ReadSafeText("Choose a username");
        if (username == "" || FindUser(username) != null)
        {
            Fail("Username is empty or already taken.");
            return;
        }
        string password = ReadPassword("Choose a password (min 4 characters)");
        if (password.Length < 4 || password.Contains(','))
        {
            Fail("Password too short or contains a comma.");
            return;
        }
        string fullName = ReadSafeText("Full name");
        if (fullName == "")
        {
            Fail("Name cannot be empty.");
            return;
        }
        int type = ChooseOption("Card type", PassengerTypes.MenuOptions);
        string[] security = AskSecurityQuestion();

        Card card = CreateCard(fullName, type, 0m);
        Commuter commuter = new Commuter(username, password, fullName, card.CardId);
        commuter.SecurityQuestion = security[0];
        commuter.SecurityAnswer = User.CleanAnswer(security[1]);
        users.Add(commuter);
        SaveData();
        LogAs(username, "Signed up as commuter (card " + card.CardId + ")");
        Success("Account created. Your card ID is " + card.CardId + " (" + card.TypeName + "). Log in and load your balance.");
    }

    private void OpenMenuFor(User user)
    {
        if (user is Admin) { AdminMenu(user); }
        else if (user is Driver) { DriverMenu(user); }
        else if (user is Conductor) { ConductorMenu(user); }
        else if (user is Commuter) { CommuterMenu((Commuter)user); }
    }


    //  ADMIN (BUS OPERATOR): 3 categories - financial report, manage accounts, manage buses

    private void AdminMenu(User admin)
    {
        bool open = true;
        while (open)
        {
            ShowMenuHeader("ADMIN (Bus Operator) MENU");
            int openRequests = reports.Count(r => r.Status == "Open" && r.Type == "Reactivation request");
            int openReports = reports.Count(r => r.Status == "Open") - openRequests;
            if (openRequests > 0)
            {
                Warn(openRequests + " account reactivation request(s) waiting. See 'Feedback and incident reports'.");
            }
            if (openReports > 0)
            {
                Warn(openReports + " open feedback / incident report(s) waiting for a reply.");
            }
            int choice = ChooseMenu(new string[]
            {
                "Financial report",
                "Manage accounts",
                "Manage buses",
                "Announcements",
                "Feedback and incident reports",
                "System (activity log, backup and restore)"
            });

            switch (choice)
            {
                case 1: FinancialReportMenu(); break;
                case 2: ManageAccountsMenu(admin); break;
                case 3: ManageBusesMenu(); break;
                case 4: AdminAnnouncementsMenu(); break;
                case 5: AdminReportsMenu(); break;
                case 6: SystemMenu(); break;
                case 0: open = false; break;
            }

            if (logoutNow)
            {
                open = false; // data was restored from a backup
            }
            else if (choice != 0)
            {
                ClearScreen();
            }
        }
    }

    // CATEGORY 1: FINANCIAL REPORT
    // Dashboard = quick summary with bar charts.
    // Sales report = tables for a day / month / year, then its bar chart, frequency polygon and statistics.
    private void FinancialReportMenu()
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > FINANCIAL REPORT");
                int choice = ChooseMenu(new string[]
                {
                    "Dashboard",
                    "Sales report",
                    "Peak hours",
                    "All trips (newest first)"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1: ShowDashboard(); break;
                    case 2: SalesReport(); break;
                    case 3: ShowPeakHours(); break;
                    case 4:
                        List<Trip> recent = trips.OrderByDescending(t => t.TripTime).ToList();
                        ShowTripTable("All trips (newest first)", recent, true);
                        break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    // CATEGORY 2: MANAGE ACCOUNTS
    private void ManageAccountsMenu(User admin)
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > MANAGE ACCOUNTS");
                int choice = ChooseMenu(new string[]
                {
                    "Create staff account (driver / conductor / admin)",
                    "View all accounts",
                    "Search accounts (driver, conductor, commuter, admin)",
                    "View / search cards",
                    "Activate / deactivate an account",
                    "Reset a user's password (forgot password)",
                    "Delete an account"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1: CreateStaffAccount(); break;
                    case 2: ViewAllAccounts(); break;
                    case 3: SearchAccounts(admin); break;
                    case 4: SearchCards(); break;
                    case 5: ToggleAccountActive(admin); break;
                    case 6: ResetUserPassword(); break;
                    case 7: DeleteAccount(admin); break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    // CATEGORY 3: MANAGE BUSES
    private void ManageBusesMenu()
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > MANAGE BUSES");
                int choice = ChooseMenu(new string[]
                {
                    "Register a bus",
                    "View buses (driver, conductor, route)",
                    "Update a bus (route / driver / conductor)",
                    "Remove a bus",
                    "View routes and stops",
                    "Manage routes and stops (add route / add stop / remove stop)",
                    "Fare rates (view / change)"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1: RegisterBus(); break;
                    case 2: ShowBusesTable(); break;
                    case 3: UpdateBus(); break;
                    case 4: RemoveBus(); break;
                    case 5:
                        ShowRoutes();
                        foreach (Route r in routes) { ShowStops(r); }
                        break;
                    case 6: ManageRoutes(); break;
                    case 7: FareRates(); break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    //  Manage accounts: activate / deactivate, reset password

    // A deactivated account cannot log in, but it is not deleted (its records stay linked to it).
    private void ToggleAccountActive(User admin)
    {
        ShowMenuHeader("Activate / Deactivate an Account");
        ViewAllAccounts();
        int pick = ReadInt("Account number", 1, users.Count);
        SetActiveFor(admin, users[pick - 1]);
    }

    // Deactivates an active account, or activates an inactive one. Used by the menu and by Search accounts.
    private void SetActiveFor(User admin, User target)
    {
        if (target.Username == admin.Username)
        {
            Fail("You cannot deactivate your own account.");
            return;
        }

        if (target.Active)
        {
            ChooseOption("Deactivate '" + target.Username + "'? They will not be able to log in.", new string[] { "Yes, deactivate" });
            target.Active = false;
            SaveData();
            Log("Deactivated account '" + target.Username + "'");
            Success("Account '" + target.Username + "' is now inactive.");
        }
        else
        {
            ChooseOption("Activate '" + target.Username + "' again?", new string[] { "Yes, activate" });
            target.Active = true;
            // Close any open reactivation request from this account.
            foreach (FeedbackReport request in reports.Where(r => r.Type == "Reactivation request" &&
                                                                  r.FromUsername == target.Username && r.Status == "Open"))
            {
                request.Status = "Resolved";
                request.Reply = "Your account was reactivated.";
            }
            SaveData();
            Log("Activated account '" + target.Username + "'");
            Success("Account '" + target.Username + "' is active again.");
        }
    }

    // For users who forgot their password: the admin sets a new one.
    private void ResetUserPassword()
    {
        ShowMenuHeader("Reset a User's Password");
        ViewAllAccounts();
        int pick = ReadInt("Account number", 1, users.Count);
        ResetPasswordFor(users[pick - 1]);
    }

    // Sets a new password for one account. Used by the menu and by Search accounts.
    private void ResetPasswordFor(User target)
    {
        string newPass = ReadPassword("New password for '" + target.Username + "' (min 4 characters)");
        if (newPass.Length < 4 || newPass.Contains(','))
        {
            Fail("Password too short or contains a comma.");
            return;
        }
        if (ReplaceUser(target, newPass) == null)
        {
            return;
        }
        SaveData();
        Log("Reset the password of '" + target.Username + "'");
        Success("Password of '" + target.Username + "' was reset. Give the new password to the user.");
    }


    //  ANNOUNCEMENTS (admin)

    private void AdminAnnouncementsMenu()
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > ANNOUNCEMENTS");
                int choice = ChooseMenu(new string[]
                {
                    "Post an announcement",
                    "View all announcements",
                    "Delete an announcement"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1: PostAnnouncement(); break;
                    case 2: ShowAnnouncementsTable("All announcements", announcements.OrderByDescending(a => a.PostedAt).ToList()); break;
                    case 3: DeleteAnnouncement(); break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    private void PostAnnouncement()
    {
        ShowMenuHeader("Post an Announcement");
        int who = ChooseOption("Who should see it?", new string[] { "Everyone", "Commuters only", "Staff only (drivers and conductors)" });
        string audience = "All";
        if (who == 2)
        {
            audience = "Commuters";
        }
        else if (who == 3)
        {
            audience = "Staff";
        }

        Dim("Examples: Bus GXC 892 is delayed by 30 minutes. / No trips to Bato Port on December 25.");
        string message = ReadSafeText("Message");
        if (message == "")
        {
            Fail("The message cannot be empty.");
            return;
        }

        int id = 1;
        if (announcements.Count > 0)
        {
            id = announcements.Max(a => a.Id) + 1;
        }
        string postedBy = "admin";
        if (currentUser != null)
        {
            postedBy = currentUser.Username;
        }
        announcements.Add(new Announcement(id, audience, postedBy, DateTime.Now, message));
        SaveData();
        Log("Posted announcement #" + id);
        Success("Announcement #" + id + " posted. " + AudienceText(audience) + " will see it when they log in.");
    }

    private void DeleteAnnouncement()
    {
        ShowMenuHeader("Delete an Announcement");
        if (announcements.Count == 0)
        {
            Warn("There are no announcements.");
            return;
        }
        ShowAnnouncementsTable("All announcements", announcements.OrderByDescending(a => a.PostedAt).ToList());
        int id = ReadInt("Announcement # to delete", 1, announcements.Max(a => a.Id));
        Announcement? target = announcements.FirstOrDefault(a => a.Id == id);
        if (target == null)
        {
            Fail("There is no announcement #" + id + ".");
            return;
        }
        ChooseOption("Delete announcement #" + id + "?", new string[] { "Yes, delete it" });
        announcements.Remove(target);
        SaveData();
        Log("Deleted announcement #" + id);
        Success("Announcement #" + id + " deleted.");
    }


    //  FEEDBACK AND INCIDENT REPORTS (admin)

    private void AdminReportsMenu()
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > FEEDBACK AND INCIDENT REPORTS");
                int choice = ChooseMenu(new string[]
                {
                    "View open reports",
                    "View all reports",
                    "Reply and mark as resolved (also reactivation requests)"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1:
                        ShowReportsTable("Open reports", reports.Where(r => r.Status == "Open").OrderBy(r => r.CreatedAt).ToList(), true);
                        break;
                    case 2:
                        ShowReportsTable("All reports", reports.OrderByDescending(r => r.CreatedAt).ToList(), true);
                        ShowReportSummary();
                        break;
                    case 3: ResolveReport(); break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    private void ShowReportSummary()
    {
        List<string[]> rows = new List<string[]>();
        foreach (var g in reports.GroupBy(r => r.Type).OrderBy(g => g.Key))
        {
            rows.Add(new string[] { g.Key, g.Count().ToString(), g.Count(r => r.Status == "Open").ToString(),
                                    g.Count(r => r.Status == "Resolved").ToString() });
        }
        TableView.Show("Reports per type", new string[] { "Type", "Total", "Open", "Resolved" }, rows);
    }

    private void ResolveReport()
    {
        ShowMenuHeader("Reply and Mark as Resolved");
        List<FeedbackReport> open = reports.Where(r => r.Status == "Open").OrderBy(r => r.CreatedAt).ToList();
        if (open.Count == 0)
        {
            Success("There are no open reports.");
            return;
        }
        ShowReportsTable("Open reports", open, true);
        int id = ReadInt("Report # to resolve", 1, reports.Max(r => r.Id));
        FeedbackReport? target = open.FirstOrDefault(r => r.Id == id);
        if (target == null)
        {
            Fail("Report #" + id + " is not an open report.");
            return;
        }

        if (target.Type == "Reactivation request")
        {
            ReviewReactivationRequest(target);
            return;
        }

        string reply = ReadSafeText("Reply to " + PersonName(target.FromUsername) + " (Enter = no reply)");
        target.Reply = reply;
        target.Status = "Resolved";
        SaveData();
        Log("Resolved report #" + id);
        Success("Report #" + id + " is resolved. The sender can see your reply in their menu.");
    }


    // The admin approves (the account is activated again) or declines a reactivation request.
    private void ReviewReactivationRequest(FeedbackReport request)
    {
        User? user = FindUser(request.FromUsername);
        if (user == null)
        {
            request.Status = "Resolved";
            request.Reply = "The account no longer exists.";
            SaveData();
            Warn("Account '" + request.FromUsername + "' no longer exists. The request was closed.");
            return;
        }

        Say("Account: " + user.Username + " - " + user.FullName + " (" + user.Role + ")");
        Say("Reason: " + request.Message);
        if (user.Active)
        {
            Dim("This account is already active.");
        }

        int decision = ChooseOption("Reactivate this account?", new string[] { "Approve - reactivate the account", "Decline" });
        string reply = ReadSafeText("Reply to " + user.FullName + " (Enter = no reply)");
        if (decision == 1)
        {
            user.Active = true;
            if (reply == "")
            {
                reply = "Your account was reactivated.";
            }
            Log("Approved reactivation request #" + request.Id + " and activated '" + user.Username + "'");
            Success("Account '" + user.Username + "' is active again. They can now log in.");
        }
        else
        {
            if (reply == "")
            {
                reply = "Your request was declined.";
            }
            Log("Declined reactivation request #" + request.Id + " of '" + user.Username + "'");
            Warn("Request #" + request.Id + " was declined. The account stays inactive.");
        }
        request.Reply = reply;
        request.Status = "Resolved";
        SaveData();
    }


    //  SYSTEM: activity log, backup and restore (admin)

    private void SystemMenu()
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("ADMIN > SYSTEM");
                int choice = ChooseMenu(new string[]
                {
                    "Activity log",
                    "Back up data",
                    "Restore data from a backup"
                }, "Back to Admin menu");

                switch (choice)
                {
                    case 1: ShowActivityLog(); break;
                    case 2: BackupData(); break;
                    case 3: RestoreData(); break;
                    case 0: open = false; break;
                }

                if (choice != 0)
                {
                    WaitForBack();
                }
                if (logoutNow)
                {
                    open = false;
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    private void ShowActivityLog()
    {
        ShowMenuHeader("Activity Log");
        int choice = ChooseOption("Show", new string[] { "All activities (newest first)", "Activities of one user" });
        List<string[]> all = store.LoadActivity();
        string title = "All activities (newest first)";
        if (choice == 2)
        {
            string username = ReadText("Username");
            all = all.Where(a => a[1].Equals(username, StringComparison.OrdinalIgnoreCase)).ToList();
            title = "Activities of '" + username + "' (newest first)";
        }

        List<string[]> rows = new List<string[]>();
        int n = 0;
        for (int i = all.Count - 1; i >= 0; i--)
        {
            n++;
            string time = all[i][0];
            if (DateTime.TryParse(all[i][0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime t))
            {
                time = t.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture);
            }
            rows.Add(new string[] { n.ToString(), time, all[i][1], all[i][2] });
        }
        ShowPaged(title, new string[] { "#", "Date/Time", "User", "Activity" }, rows);
        Dim(" Total activities recorded: " + all.Count);
    }

    private void BackupData()
    {
        ShowMenuHeader("Back Up Data");
        SaveData();
        string folder = store.Backup();
        if (folder != "")
        {
            Log("Made a backup");
            Success("Backup saved in: " + folder);
        }
    }

    private void RestoreData()
    {
        ShowMenuHeader("Restore Data from a Backup");
        List<string> backups = store.ListBackups();
        if (backups.Count == 0)
        {
            Warn("There are no backups yet. Make one with 'Back up data' first.");
            return;
        }
        string[] options = new string[backups.Count];
        for (int i = 0; i < backups.Count; i++)
        {
            options[i] = Markup.Escape(backups[i]);
        }
        int pick = ChooseOption("Choose a backup (newest first)", options);
        string chosen = backups[pick - 1];
        ChooseOption("Restore " + chosen + "? The current data will be replaced (a backup of it is made first).",
                     new string[] { "Yes, restore it" });

        SaveData();
        string safety = store.Backup();
        if (safety == "")
        {
            Fail("Could not back up the current data, so nothing was restored.");
            return;
        }
        if (!store.Restore(chosen))
        {
            return;
        }
        LoadData();
        Log("Restored data from " + chosen);
        Success("Data restored from " + chosen + ". The data before the restore was saved in: " + safety);
        Warn("You will now be logged out so the restored accounts are used.");
        logoutNow = true;
    }

    private void CreateStaffAccount()
    {
        ShowMenuHeader("Create Staff Account");
        int roleNo = ChooseOption("Role", new string[] { "Driver", "Conductor", "Admin" });
        string role = "Driver";
        if (roleNo == 2) { role = "Conductor"; }
        if (roleNo == 3) { role = "Admin"; }

        string username = ReadSafeText("Username");
        if (username == "" || FindUser(username) != null)
        {
            Fail("Username is empty or already taken.");
            return;
        }
        string password = ReadPassword("Password (min 4 characters)");
        if (password.Length < 4 || password.Contains(','))
        {
            Fail("Password too short or contains a comma.");
            return;
        }
        string fullName = ReadSafeText("Full name");
        if (fullName == "")
        {
            Fail("Name cannot be empty.");
            return;
        }
        string extra = "";
        if (role == "Driver")
        {
            extra = ReadSafeText("Driver's license no.");
        }

        User? user = User.Create(role, username, password, fullName, extra);
        if (user != null)
        {
            users.Add(user);
            SaveData();
            Log("Created " + role + " account '" + username + "'");
            Success(role + " account '" + username + "' created.");
        }
    }

    // All accounts in one table. Drivers and conductors also show the bus and route they are assigned to.
    private void ViewAllAccounts()
    {
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < users.Count; i++)
        {
            rows.Add(AccountRow(users[i], i + 1));
        }
        TableView.Show("User Accounts", AccountHeaders, rows);
    }

    private static readonly string[] AccountHeaders =
        { "#", "Username", "Full name", "Role", "Details", "Bus (route)", "Status" };

    // One row of the accounts table. "number" is the account's number in the full list,
    // so the admin can use the same number to activate, reset or delete the account.
    private string[] AccountRow(User u, int number)
    {
        string detail = "-";
        if (u is Driver d) { detail = "License: " + d.LicenseNo; }
        if (u is Commuter c) { detail = "Card: " + c.CardId; }

        string busText = "-";
        if (u is Driver || u is Conductor)
        {
            busText = "Unassigned";
            Bus? bus = FindBusOf(u);
            if (bus != null)
            {
                busText = bus.Plate + " (" + bus.RouteCode + ")";
            }
        }
        string status = "Active";
        if (!u.Active)
        {
            status = "Inactive";
        }
        return new string[] { number.ToString(), u.Username, u.FullName, u.Role, detail, busText, status };
    }

    // SEARCH ACCOUNTS: choose a role (or all), then type a keyword.
    // The keyword is matched with the username, full name, license no., card ID and bus plate.
    // After the results, the admin can open one account to see its details or act on it.
    private void SearchAccounts(User admin)
    {
        ShowMenuHeader("Search Accounts");
        int roleNo = ChooseOption("Search in", new string[] { "All accounts", "Drivers", "Conductors", "Commuters", "Admins" });
        string[] roleNames = { "", "Driver", "Conductor", "Commuter", "Admin" };
        string role = roleNames[roleNo - 1];

        string keyword = ReadText("Username, name, license no., card ID or bus plate (Enter = show all)");

        List<User> found = new List<User>();
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < users.Count; i++)
        {
            User u = users[i];
            if (role != "" && u.Role != role)
            {
                continue;
            }
            string[] row = AccountRow(u, i + 1);
            // Searchable text: username, full name, details (license / card) and bus plate
            bool match = keyword == "" ||
                         row[1].Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                         row[2].Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                         row[4].Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                         row[5].Contains(keyword, StringComparison.OrdinalIgnoreCase);
            if (match)
            {
                found.Add(u);
                rows.Add(row);
            }
        }

        string title = "Search results";
        if (role != "")
        {
            title = role + "s";
        }
        if (keyword != "")
        {
            title += " matching '" + keyword + "'";
        }
        TableView.Show(title, AccountHeaders, rows);
        Dim(" Found " + found.Count + " account(s).");
        if (found.Count == 0)
        {
            return;
        }

        // Pick one of the accounts found (or Done).
        List<string> choices = new List<string>();
        foreach (User u in found)
        {
            choices.Add(Markup.Escape(u.Username + " - " + u.FullName + " (" + u.Role + ")"));
        }
        choices.Add("Done");
        SelectionPrompt<string> prompt = new SelectionPrompt<string>();
        prompt.Title = "[bold]Open an account to see details or take action[/]";
        prompt.HighlightStyle = new Style(Color.Yellow);
        prompt.PageSize = 15;
        prompt.AddChoices(choices);
        int index = choices.IndexOf(AnsiConsole.Prompt(prompt));
        if (index == choices.Count - 1)
        {
            return;
        }
        OpenAccount(admin, found[index].Username);
    }

    // The actions for one account found by Search accounts. Repeats until "Back".
    private void OpenAccount(User admin, string username)
    {
        while (true)
        {
            // Find the account again each time: resetting a password replaces the User object.
            User? target = FindUser(username);
            if (target == null)
            {
                return;
            }

            string activeAction = "Deactivate account";
            if (!target.Active)
            {
                activeAction = "Activate account";
            }

            SelectionPrompt<string> prompt = new SelectionPrompt<string>();
            prompt.Title = "[bold]" + Markup.Escape(target.Username + " - " + target.FullName) + "[/]";
            prompt.HighlightStyle = new Style(Color.Yellow);
            prompt.AddChoices(new string[] { "View details", "Reset password", activeAction, "Back" });
            string picked = AnsiConsole.Prompt(prompt);

            if (picked == "Back")
            {
                return;
            }
            try
            {
                if (picked == "View details")
                {
                    ShowAccountDetails(target);
                }
                else if (picked == "Reset password")
                {
                    ResetPasswordFor(target);
                }
                else
                {
                    SetActiveFor(admin, target);
                }
            }
            catch (OperationCanceledException)
            {
                Warn("Cancelled.");
            }
            AnsiConsole.WriteLine();
        }
    }

    // Everything about one account: profile, bus (driver / conductor) or card (commuter),
    // trips today, reports sent and the latest activities.
    private void ShowAccountDetails(User user)
    {
        string status = "Active";
        if (!user.Active)
        {
            status = "Inactive";
        }
        string question = "not set";
        if (user.SecurityQuestion != "")
        {
            question = "set";
        }

        List<string[]> rows = new List<string[]>();
        rows.Add(new string[] { "Username", user.Username });
        rows.Add(new string[] { "Full name", user.FullName });
        rows.Add(new string[] { "Role", user.Role });
        rows.Add(new string[] { "Status", status });
        rows.Add(new string[] { "Security question", question });

        if (user is Driver || user is Conductor)
        {
            if (user is Driver d)
            {
                rows.Add(new string[] { "License no.", d.LicenseNo });
            }
            Bus? bus = FindBusOf(user);
            if (bus == null)
            {
                rows.Add(new string[] { "Bus", "Unassigned" });
            }
            else
            {
                Route? route = FindRoute(bus.RouteCode);
                string routeName = bus.RouteCode;
                if (route != null)
                {
                    routeName = route.Name;
                }
                string partnerRole = "Conductor";
                string partner = bus.ConductorUsername;
                if (user is Conductor)
                {
                    partnerRole = "Driver";
                    partner = bus.DriverUsername;
                }
                List<Trip> today = trips.Where(t => t.BusPlate == bus.Plate && t.TripTime.Date == DateTime.Today).ToList();

                rows.Add(new string[] { "Bus", bus.Plate + " - " + bus.Model + " (" + OperatorOf(bus) + ")" });
                rows.Add(new string[] { "Route", routeName });
                rows.Add(new string[] { partnerRole, NameOf(partner) });
                rows.Add(new string[] { "Passengers today", today.Count.ToString() });
                rows.Add(new string[] { "Sales today", Money(today.Sum(t => t.Fare)) });
            }
        }
        else if (user is Commuter c)
        {
            Card? card = FindCard(c.CardId);
            if (card == null)
            {
                rows.Add(new string[] { "Card", c.CardId + " (not found)" });
            }
            else
            {
                List<Trip> myTrips = trips.Where(t => t.CardId == card.CardId).ToList();
                string lastTrip = "-";
                if (myTrips.Count > 0)
                {
                    Trip last = myTrips.OrderByDescending(t => t.TripTime).First();
                    lastTrip = last.TripTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture) + ", " +
                               last.BoardingStop + " to " + last.DestinationStop;
                }
                rows.Add(new string[] { "Card", card.CardId + " (" + card.TypeName + ")" });
                rows.Add(new string[] { "Balance", Money(card.Balance) });
                rows.Add(new string[] { "Total trips", myTrips.Count.ToString() });
                rows.Add(new string[] { "Last trip", lastTrip });
            }
        }

        List<FeedbackReport> sent = reports.Where(r => r.FromUsername == user.Username).ToList();
        rows.Add(new string[] { "Reports sent", sent.Count + " (" + sent.Count(r => r.Status == "Open") + " open)" });
        TableView.Show("Account Details - " + user.Username, new string[] { "Item", "Value" }, rows);

        // The 5 latest activities of this account, from activity.csv
        List<string[]> activity = store.LoadActivity()
                                       .Where(a => a[1].Equals(user.Username, StringComparison.OrdinalIgnoreCase))
                                       .ToList();
        List<string[]> activityRows = new List<string[]>();
        for (int i = activity.Count - 1; i >= 0 && activityRows.Count < 5; i--)
        {
            string time = activity[i][0];
            if (DateTime.TryParse(activity[i][0], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime when))
            {
                time = when.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture);
            }
            activityRows.Add(new string[] { time, activity[i][2] });
        }
        TableView.Show("Latest activities", new string[] { "Date/Time", "Activity" }, activityRows);
    }

    // Manage accounts: delete an account. A driver / conductor is also taken off their bus.
    // A commuter's card and trip records are kept (they are part of the sales records).
    private void DeleteAccount(User admin)
    {
        ShowMenuHeader("Delete Account");
        ViewAllAccounts();
        int pick = ReadInt("Account number to delete", 1, users.Count);
        User target = users[pick - 1];

        if (target.Username == admin.Username)
        {
            Fail("You cannot delete your own account.");
            return;
        }

        ChooseOption("Delete account '" + target.Username + "' (" + target.Role + ")?", new string[] { "Yes, delete it" });

        foreach (Bus b in buses)
        {
            if (b.DriverUsername == target.Username) { b.DriverUsername = ""; }
            if (b.ConductorUsername == target.Username) { b.ConductorUsername = ""; }
        }
        users.Remove(target);
        SaveData();
        Log("Deleted " + target.Role + " account '" + target.Username + "'");
        Success("Account '" + target.Username + "' deleted.");
        if (target is Commuter commuter)
        {
            Say("Card " + commuter.CardId + " and its trip records are kept.");
        }
    }

    private string PickUser<T>(string title) where T : User
    {
        List<User> list = users.Where(u => u is T).ToList();
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i < list.Count; i++)
        {
            rows.Add(new string[] { (i + 1).ToString(), list[i].Username, list[i].FullName });
        }
        TableView.Show(title, new string[] { "#", "Username", "Full name" }, rows);
        int unassignedNo = list.Count + 1;
        Dim(" " + unassignedNo + ". Leave unassigned");
        int pick = ReadInt("Choose number", 1, unassignedNo);
        if (pick == unassignedNo)
        {
            return "";
        }
        return list[pick - 1].Username;
    }

    private Route? PickRoute()
    {
        if (routes.Count == 0)
        {
            Warn("No routes available.");
            return null;
        }
        ShowRoutes();
        int pick = ReadInt("Choose route number", 1, routes.Count);
        return routes[pick - 1];
    }

    private bool CrewIsFree(string username, Bus current)
    {
        if (username == "")
        {
            return true;
        }
        foreach (Bus b in buses)
        {
            if (b != current && (b.DriverUsername == username || b.ConductorUsername == username))
            {
                Warn(NameOf(username) + " is already assigned to bus " + b.Plate + ". Left unassigned.");
                return false;
            }
        }
        return true;
    }

    private void RegisterBus()
    {
        ShowMenuHeader("Register Bus");
        string plate = ReadSafeText("Plate number").ToUpper();
        if (plate == "" || FindBusByPlate(plate) != null)
        {
            Fail("Plate is empty or already registered.");
            return;
        }
        string model = ReadSafeText("Model");
        int capacity = ReadInt("Seating capacity (1-100)", 1, 100);
        string operatorName = ReadSafeText("Bus operator / company (Enter = none)");
        Route? route = PickRoute();
        if (route == null)
        {
            return;
        }

        Bus bus = new Bus(plate, model, capacity, operatorName, route.Code, "", "", true);

        string driver = PickUser<Driver>("Drivers");
        if (CrewIsFree(driver, bus)) { bus.DriverUsername = driver; }
        string conductor = PickUser<Conductor>("Conductors");
        if (CrewIsFree(conductor, bus)) { bus.ConductorUsername = conductor; }

        buses.Add(bus);
        SaveData();
        Log("Registered bus " + plate + " on route " + route.Code);
        Success("Bus " + plate + " registered on route " + route.Code + ".");
    }

    private void UpdateBus()
    {
        ShowMenuHeader("Update Bus");
        if (buses.Count == 0)
        {
            Warn("No buses registered yet.");
            return;
        }
        ShowBusesTable();
        int pick = ReadInt("Choose bus number", 1, buses.Count);
        Bus bus = buses[pick - 1];

        string operatorName = ReadSafeText("Bus operator / company (Enter = keep " + OperatorOf(bus) + ")");
        Route? route = PickRoute();
        string driver = PickUser<Driver>("Drivers");
        if (!CrewIsFree(driver, bus)) { driver = ""; }
        string conductor = PickUser<Conductor>("Conductors");
        if (!CrewIsFree(conductor, bus)) { conductor = ""; }

        // Apply the changes only after every question was answered (so cancel changes nothing).
        if (operatorName != "")
        {
            bus.OperatorName = operatorName;
        }
        if (route != null)
        {
            bus.RouteCode = route.Code;
            bus.GoingForward = true;
        }
        bus.DriverUsername = driver;
        bus.ConductorUsername = conductor;
        SaveData();
        Log("Updated bus " + bus.Plate);
        Success("Bus updated.");
    }

    // Manage buses: remove a bus. Its past trip records are kept for the sales reports.
    private void RemoveBus()
    {
        ShowMenuHeader("Remove Bus");
        if (buses.Count == 0)
        {
            Warn("No buses registered yet.");
            return;
        }
        ShowBusesTable();
        int pick = ReadInt("Choose bus number to remove", 1, buses.Count);
        Bus bus = buses[pick - 1];

        ChooseOption("Remove bus " + bus.Plate + "?", new string[] { "Yes, remove it" });

        buses.Remove(bus);
        SaveData();
        Log("Removed bus " + bus.Plate);
        Success("Bus " + bus.Plate + " removed. Its past trip records are kept.");
    }

    //  Manage routes and stops

    private void ManageRoutes()
    {
        ShowMenuHeader("Manage Routes and Stops");
        int choice = ChooseOption("What do you want to do?",
                                  new string[] { "Add a new route", "Add a stop to a route", "Remove a stop from a route" });
        if (choice == 1)
        {
            AddRoute();
        }
        else if (choice == 2)
        {
            AddStopToRoute();
        }
        else
        {
            RemoveStopFromRoute();
        }
    }

    private void AddRoute()
    {
        ShowMenuHeader("Add a New Route");
        string code = ReadSafeText("Route code (example: NORTH)").ToUpper().Replace(" ", "");
        if (code == "" || FindRoute(code) != null)
        {
            Fail("Route code is empty or already used.");
            return;
        }
        string name = ReadSafeText("Route name (example: North Route (NBT to Danao))");
        string forwardName = ReadSafeText("Direction from the first to the last stop (example: Northbound)");
        string reverseName = ReadSafeText("Direction from the last to the first stop (example: Southbound)");
        if (name == "" || forwardName == "" || reverseName == "")
        {
            Fail("Route name and direction names cannot be empty.");
            return;
        }
        string firstStop = ReadSafeText("First stop name (this is km 0)");
        if (firstStop == "")
        {
            Fail("Stop name cannot be empty.");
            return;
        }

        Route route = new Route(code, name, forwardName, reverseName);
        route.AddStop(firstStop, 0);
        Dim("Add the next stops in order. Press Enter on the stop name when you are done.");
        while (true)
        {
            string stopName = ReadSafeText("Stop " + (route.Stops.Count + 1) + " name (Enter = done)");
            if (stopName == "")
            {
                if (route.Stops.Count >= 2)
                {
                    break;
                }
                Fail("A route needs at least 2 stops.");
                continue;
            }
            double km = ReadKm("Km from " + firstStop + " (more than " + Km(route.TotalKm) + ")", route.TotalKm);
            route.AddStop(stopName, km);
        }

        routes.Add(route);
        store.SaveRoutes(routes);
        ShowStops(route);
        Log("Added route " + code);
        Success("Route " + code + " added with " + route.Stops.Count + " stops. You can now register buses on it.");
    }

    private void AddStopToRoute()
    {
        ShowMenuHeader("Add a Stop");
        Route? route = PickRoute();
        if (route == null)
        {
            return;
        }
        ShowStops(route);

        string name = ReadSafeText("New stop name");
        if (name == "" || route.Stops.Any(st => st.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            Fail("Stop name is empty or already on this route.");
            return;
        }
        string startName = "the first stop";
        if (route.Stops.Count > 0)
        {
            startName = route.Stops[0].Name;
        }
        double km = ReadKm("Km from " + startName, 0);
        if (route.Stops.Any(st => Math.Abs(st.KmFromStart - km) < 0.001))
        {
            Fail("Another stop is already at " + Km(km) + " km.");
            return;
        }

        route.InsertStop(name, km);
        store.SaveRoutes(routes);
        ShowStops(route);
        Log("Added stop '" + name + "' to route " + route.Code);
        Success("Stop '" + name + "' added to route " + route.Code + ".");
    }

    private void RemoveStopFromRoute()
    {
        ShowMenuHeader("Remove a Stop");
        Route? route = PickRoute();
        if (route == null)
        {
            return;
        }
        if (route.Stops.Count <= 2)
        {
            Fail("A route needs at least 2 stops, so no stop can be removed.");
            return;
        }
        ShowStops(route);

        int pick = ReadInt("Stop number to remove", 1, route.Stops.Count);
        string removed = route.Stops[pick - 1].Name;
        ChooseOption("Remove stop '" + removed + "'?", new string[] { "Yes, remove it" });

        route.RemoveStopAt(pick - 1);
        store.SaveRoutes(routes);
        ShowStops(route);
        Log("Removed stop '" + removed + "' from route " + route.Code);
        Success("Stop '" + removed + "' removed. Past trip records are kept.");
        if (pick == 1)
        {
            Dim("The next stop is now the first stop (km 0).");
        }
    }


    //  Fare rates

    private void FareRates()
    {
        ShowMenuHeader("Fare Rates");
        ShowFareTable();
        AnsiConsole.WriteLine();
        if (!AskYesNo("Change the fare rates?"))
        {
            return;
        }

        decimal newBaseFare = ReadAmount("Base fare (P)");
        decimal newBaseKm = ReadAmount("Km covered by the base fare");
        decimal newPerKm = ReadAmount("Fare per extra km (P)");
        try
        {
            calculator.SetRates(newBaseFare, (double)newBaseKm, newPerKm);
            store.SaveFare(calculator);
            Log("Changed fare rates to " + Money(calculator.BaseFare) + " + " + Money(calculator.PerExtraKm) + "/km");
            Success("Fare rates updated. New trips use the new rates; past trips keep their fares.");
            ShowFareTable();
        }
        catch (ArgumentException ex)
        {
            Fail(ex.Message);
        }
    }

    private void ShowFareTable()
    {
        List<string[]> rateRows = new List<string[]>();
        rateRows.Add(new string[] { "Base fare", Money(calculator.BaseFare) + " for the first " + Km(calculator.BaseKm) + " km" });
        rateRows.Add(new string[] { "Each extra km", Money(calculator.PerExtraKm) });
        rateRows.Add(new string[] { "Discount", "20% for Student, Senior Citizen and PWD" });
        TableView.Show("Current fare rates", new string[] { "Item", "Rate" }, rateRows);

        Card regular = new RegularCard("-", "-", 0m);
        Card discounted = new DiscountedCard("-", "-", 0m, "Student");
        double[] sampleKm = { 5, 10, 20, 50, 100, 150 };
        List<string[]> sampleRows = new List<string[]>();
        foreach (double km in sampleKm)
        {
            decimal baseFare = calculator.ComputeBaseFare(km);
            sampleRows.Add(new string[] { Km(km) + " km", Money(regular.ComputeFare(baseFare)), Money(discounted.ComputeFare(baseFare)) });
        }
        TableView.Show("Sample fares", new string[] { "Distance", "Regular", "Student / Senior / PWD (20% off)" }, sampleRows);
    }

    private void SearchCards()
    {
        ShowMenuHeader("Cards");
        string keyword = ReadText("Card ID or part of holder's name (Enter = show all)");
        List<Card> found = new List<Card>();
        foreach (Card c in cards)
        {
            bool match = keyword == "" ||
                         c.CardId.Equals(keyword, StringComparison.OrdinalIgnoreCase) ||
                         c.HolderName.Contains(keyword, StringComparison.OrdinalIgnoreCase);
            if (match)
            {
                found.Add(c);
            }
        }
        ShowCardsTable(found);
    }


    //  Dashboard: summary of sales with bar charts

    private void ShowDashboard()
    {
        ShowMenuHeader("Dashboard - Sales Summary");
        DateTime today = DateTime.Today;

        List<Trip> todayTrips = trips.Where(t => t.TripTime.Date == today).ToList();
        List<Trip> monthTrips = trips.Where(t => t.TripTime.Year == today.Year && t.TripTime.Month == today.Month).ToList();
        List<Trip> yearTrips = trips.Where(t => t.TripTime.Year == today.Year).ToList();

        // Summary table: trips and sales for today, this month, this year and all time
        List<string[]> summaryRows = new List<string[]>();
        summaryRows.Add(SummaryRow("Today", todayTrips));
        summaryRows.Add(SummaryRow("This month", monthTrips));
        summaryRows.Add(SummaryRow("This year", yearTrips));
        summaryRows.Add(SummaryRow("All time", trips));
        // Four tiles at the top: the main numbers at a glance.
        AnsiConsole.WriteLine();
        AnsiConsole.Write(new Columns(
            KpiTile("TODAY", Money(todayTrips.Sum(t => t.Fare)), todayTrips.Count + " trips", "green"),
            KpiTile("THIS MONTH", Money(monthTrips.Sum(t => t.Fare)), monthTrips.Count + " trips", "aqua"),
            KpiTile("THIS YEAR", Money(yearTrips.Sum(t => t.Fare)), yearTrips.Count + " trips", "yellow"),
            KpiTile("ON BOARD NOW", buses.Sum(b => b.OnBoard).ToString(), buses.Count + " buses", "dodgerblue1")));

        TableView.Show("Summary", new string[] { "Period", "Trips", "Sales", "Average fare" }, summaryRows);

        // Other quick numbers
        int cashTrips = trips.Count(t => t.CardId == "CASH");
        int cardTrips = trips.Count - cashTrips;
        string topRoute = "-";
        string topBus = "-";
        if (trips.Count > 0)
        {
            var bestRoute = trips.GroupBy(t => t.RouteCode).OrderByDescending(g => g.Sum(t => t.Fare)).First();
            topRoute = bestRoute.Key + " (" + Money(bestRoute.Sum(t => t.Fare)) + ")";
            var bestBus = trips.GroupBy(t => t.BusPlate).OrderByDescending(g => g.Sum(t => t.Fare)).First();
            topBus = bestBus.Key + " (" + Money(bestBus.Sum(t => t.Fare)) + ")";
        }
        decimal cashInMonth = loads.Where(l => l.LoadTime.Year == today.Year && l.LoadTime.Month == today.Month).Sum(l => l.Amount);
        decimal cashInYear = loads.Where(l => l.LoadTime.Year == today.Year).Sum(l => l.Amount);
        decimal cashInAll = loads.Sum(l => l.Amount);

        int operatorCount = buses.Where(b => b.OperatorName != "").Select(b => b.OperatorName).Distinct().Count();
        string userText = users.Count + " (" + users.Count(u => u is Commuter) + " commuters, " +
                          users.Count(u => u is Driver) + " drivers, " + users.Count(u => u is Conductor) + " conductors, " +
                          users.Count(u => u is Admin) + " admins)";

        List<string[]> infoRows = new List<string[]>();
        infoRows.Add(new string[] { "Total users", userText });
        infoRows.Add(new string[] { "Inactive accounts", users.Count(u => !u.Active).ToString() });
        infoRows.Add(new string[] { "Bus operators (companies)", operatorCount.ToString() });
        infoRows.Add(new string[] { "Open feedback / incident reports", reports.Count(r => r.Status == "Open").ToString() });
        infoRows.Add(new string[] { "Registered buses", buses.Count.ToString() });
        infoRows.Add(new string[] { "Passengers on board now (all buses)", buses.Sum(b => b.OnBoard).ToString() });
        infoRows.Add(new string[] { "Registered cards", cards.Count.ToString() });
        infoRows.Add(new string[] { "Card trips / cash trips", cardTrips + " / " + cashTrips });
        infoRows.Add(new string[] { "Top route (all time)", topRoute });
        infoRows.Add(new string[] { "Top bus (all time)", topBus });
        infoRows.Add(new string[] { "Cash-in (loads) this month", Money(cashInMonth) });
        infoRows.Add(new string[] { "Cash-in (loads) this year", Money(cashInYear) });
        infoRows.Add(new string[] { "Cash-in (loads) all time", Money(cashInAll) });
        TableView.Show("At a glance", new string[] { "Item", "Value" }, infoRows);

        List<string[]> methodRows = new List<string[]>();
        foreach (string method in new string[] { "Cash", "GCash", "Maya", "Card" })
        {
            List<LoadRecord> ofMethod = loads.Where(l => l.Method == method).ToList();
            string label = method;
            if (method == "Cash")
            {
                label = "Cash (at the conductor)";
            }
            else if (method == "Card")
            {
                label = "Debit / credit card (app)";
            }
            else
            {
                label = method + " (app)";
            }
            methodRows.Add(new string[] { label, ofMethod.Count.ToString(), Money(ofMethod.Sum(l => l.Amount)) });
        }
        TableView.Show("Card loads by payment method (all time)", new string[] { "Paid with", "Loads", "Amount" }, methodRows);

        TableView.Show("Passengers by type (all time)",
                       new string[] { "Passenger type", "Trips", "Sales", "Discount given (20%)" }, PassengerTypeRows(trips));

        // Table and bar chart: sales per year (every year that has trips)
        List<string[]> yearRows = new List<string[]>();
        List<string> yearLabels = new List<string>();
        List<double> yearValues = new List<double>();
        foreach (var g in trips.GroupBy(t => t.TripTime.Year).OrderBy(g => g.Key))
        {
            yearRows.Add(new string[] { g.Key.ToString(), g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
            yearLabels.Add(g.Key.ToString());
            yearValues.Add((double)g.Sum(t => t.Fare));
        }
        TableView.Show("Sales per year", new string[] { "Year", "Trips", "Sales" }, yearRows);
        ChartView.ShowBars("Sales per year (P)", yearLabels, yearValues);

        // Bar chart: sales per month of this year
        List<string> monthLabels = new List<string>();
        List<double> monthValues = new List<double>();
        for (int month = 1; month <= 12; month++)
        {
            decimal total = yearTrips.Where(t => t.TripTime.Month == month).Sum(t => t.Fare);
            monthLabels.Add(new DateTime(today.Year, month, 1).ToString("MMM", CultureInfo.InvariantCulture));
            monthValues.Add((double)total);
        }
        ChartView.ShowBars("Sales per month in " + today.Year + " (P)", monthLabels, monthValues);

        // Bar chart: sales per route (all time)
        List<string> routeLabels = new List<string>();
        List<double> routeValues = new List<double>();
        foreach (var g in trips.GroupBy(t => t.RouteCode).OrderBy(g => g.Key))
        {
            routeLabels.Add(g.Key);
            routeValues.Add((double)g.Sum(t => t.Fare));
        }
        ChartView.ShowBars("Sales per route, all time (P)", routeLabels, routeValues);
    }

    // One small box on the dashboard: a title, a big number and a note under it.
    private Panel KpiTile(string title, string value, string note, string color)
    {
        Panel panel = new Panel(new Markup("[grey]" + Markup.Escape(title) + "[/]\n[bold " + color + "]" + Markup.Escape(value) + "[/]\n[grey]" + Markup.Escape(note) + "[/]"));
        panel.Border = BoxBorder.Rounded;
        panel.BorderStyle = Style.Parse(color);
        panel.Padding = new Padding(2, 0, 2, 0);
        return panel;
    }

    // Trips, sales and discount given for each passenger type (Regular, Student, Senior Citizen, PWD).
    private List<string[]> PassengerTypeRows(List<Trip> list)
    {
        List<string> types = new List<string>(PassengerTypes.Names);
        foreach (string other in list.Select(t => t.FareType).Distinct())
        {
            if (!types.Contains(other))
            {
                types.Add(other); // for example "Discounted" in older records
            }
        }

        List<string[]> rows = new List<string[]>();
        foreach (string type in types)
        {
            List<Trip> ofType = list.Where(t => t.FareType == type).ToList();
            string discount = "-";
            if (type != "Regular")
            {
                discount = Money(ofType.Sum(t => Math.Round(t.Fare / 0.80m - t.Fare, 2)));
            }
            rows.Add(new string[] { type, ofType.Count.ToString(), Money(ofType.Sum(t => t.Fare)), discount });
        }
        return rows;
    }

    private string[] SummaryRow(string label, List<Trip> list)
    {
        string average = "-";
        if (list.Count > 0)
        {
            average = Money(Math.Round(list.Average(t => t.Fare), 2));
        }
        return new string[] { label, list.Count.ToString(), Money(list.Sum(t => t.Fare)), average };
    }


    //  Sales report: daily, monthly, yearly
    //  (tables, bar chart, frequency polygon with statistics)

    private void SalesReport()
    {
        ShowMenuHeader("Sales Report");
        int choice = ChooseOption("Report period", new string[] { "Daily", "Monthly", "Yearly", "All time" });

        string title;
        string periodName;
        DateTime chosen;
        Func<DateTime, bool> inPeriod;

        if (choice == 1)
        {
            chosen = ReadDate("Date (yyyy-MM-dd, Enter = today)", "yyyy-MM-dd", DateTime.Today);
            inPeriod = time => time.Date == chosen.Date;
            periodName = chosen.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture);
            title = "DAILY SALES - " + periodName;
        }
        else if (choice == 2)
        {
            chosen = ReadDate("Month (yyyy-MM, Enter = this month)", "yyyy-MM", DateTime.Today);
            inPeriod = time => time.Year == chosen.Year && time.Month == chosen.Month;
            periodName = chosen.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            title = "MONTHLY SALES - " + periodName;
        }
        else if (choice == 3)
        {
            chosen = ReadDate("Year (yyyy, Enter = this year)", "yyyy", DateTime.Today);
            inPeriod = time => time.Year == chosen.Year;
            periodName = chosen.Year.ToString();
            title = "YEARLY SALES - " + periodName;
        }
        else
        {
            chosen = DateTime.Today;
            inPeriod = time => true;
            periodName = "all time";
            title = "ALL-TIME SALES";
            if (trips.Count > 0)
            {
                periodName = "all time (" + trips.Min(t => t.TripTime).Year + "-" + trips.Max(t => t.TripTime).Year + ")";
                title = "ALL-TIME SALES - " + trips.Min(t => t.TripTime).ToString("MMMM yyyy", CultureInfo.InvariantCulture) +
                        " to " + trips.Max(t => t.TripTime).ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            }
        }

        List<Trip> picked = trips.Where(t => inPeriod(t.TripTime)).ToList();
        List<LoadRecord> pickedLoads = loads.Where(l => inPeriod(l.LoadTime)).ToList();

        AnsiConsole.WriteLine();
        Rule titleRule = new Rule("[bold green]" + Markup.Escape(title) + "[/]");
        AnsiConsole.Write(titleRule);

        // Breakdown by day (monthly report) or by month (yearly report)
        if (choice == 2)
        {
            List<string[]> dayRows = new List<string[]>();
            foreach (var g in picked.GroupBy(t => t.TripTime.Date).OrderBy(g => g.Key))
            {
                dayRows.Add(new string[] { g.Key.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
            }
            TableView.Show("Sales per day", new string[] { "Day", "Trips", "Sales" }, dayRows);
        }
        else if (choice == 3)
        {
            List<string[]> monthRows = new List<string[]>();
            foreach (var g in picked.GroupBy(t => t.TripTime.Month).OrderBy(g => g.Key))
            {
                string monthName = new DateTime(chosen.Year, g.Key, 1).ToString("MMMM", CultureInfo.InvariantCulture);
                monthRows.Add(new string[] { monthName, g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
            }
            TableView.Show("Sales per month", new string[] { "Month", "Trips", "Sales" }, monthRows);
        }
        else if (choice == 4)
        {
            List<string[]> yearRows = new List<string[]>();
            foreach (var g in picked.GroupBy(t => t.TripTime.Year).OrderBy(g => g.Key))
            {
                yearRows.Add(new string[] { g.Key.ToString(), g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
            }
            TableView.Show("Sales per year", new string[] { "Year", "Trips", "Sales" }, yearRows);
        }

        // Breakdown by bus
        List<string[]> busRows = new List<string[]>();
        foreach (var g in picked.GroupBy(t => t.BusPlate).OrderBy(g => g.Key))
        {
            busRows.Add(new string[] { g.Key, g.First().RouteCode, g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
        }
        TableView.Show("Sales per bus", new string[] { "Bus", "Route", "Trips", "Sales" }, busRows);

        // Breakdown by route
        List<string[]> routeRows = new List<string[]>();
        foreach (var g in picked.GroupBy(t => t.RouteCode).OrderBy(g => g.Key))
        {
            routeRows.Add(new string[] { g.Key, g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
        }
        TableView.Show("Sales per route", new string[] { "Route", "Trips", "Sales" }, routeRows);

        // Breakdown by passenger type
        TableView.Show("Sales per passenger type",
                       new string[] { "Passenger type", "Trips", "Sales", "Discount given (20%)" }, PassengerTypeRows(picked));

        // Totals: fare sales (trips) and cash-in (money loaded onto cards)
        List<string[]> totalRows = new List<string[]>();
        totalRows.Add(new string[] { "Total trips", picked.Count.ToString() });
        totalRows.Add(new string[] { "Total fare sales", Money(picked.Sum(t => t.Fare)) });
        totalRows.Add(new string[] { "Cash-in (" + pickedLoads.Count + " card loads)", Money(pickedLoads.Sum(l => l.Amount)) });
        TableView.Show("Totals", new string[] { "Item", "Amount" }, totalRows);
        Dim(" Fare sales = fares paid for trips. Cash-in = money loaded onto cards (paid ahead, used later for fares).");

        if (picked.Count > 0)
        {
            // BAR CHART of this report
            //   daily   -> sales per bus
            //   monthly -> sales per day
            //   yearly  -> sales per month (all 12 months)
            //   all time -> sales per year
            List<string> labels = new List<string>();
            List<double> values = new List<double>();
            string chartTitle;
            if (choice == 1)
            {
                foreach (var g in picked.GroupBy(t => t.BusPlate).OrderBy(g => g.Key))
                {
                    labels.Add(g.Key);
                    values.Add((double)g.Sum(t => t.Fare));
                }
                chartTitle = "Bar chart - sales per bus, " + periodName + " (P)";
            }
            else if (choice == 2)
            {
                foreach (var g in picked.GroupBy(t => t.TripTime.Date).OrderBy(g => g.Key))
                {
                    labels.Add(g.Key.ToString("MMM dd", CultureInfo.InvariantCulture));
                    values.Add((double)g.Sum(t => t.Fare));
                }
                chartTitle = "Bar chart - sales per day, " + periodName + " (P)";
            }
            else if (choice == 4)
            {
                foreach (var g in picked.GroupBy(t => t.TripTime.Year).OrderBy(g => g.Key))
                {
                    labels.Add(g.Key.ToString());
                    values.Add((double)g.Sum(t => t.Fare));
                }
                chartTitle = "Bar chart - sales per year (P)";
            }
            else
            {
                for (int month = 1; month <= 12; month++)
                {
                    decimal total = picked.Where(t => t.TripTime.Month == month).Sum(t => t.Fare);
                    labels.Add(new DateTime(chosen.Year, month, 1).ToString("MMM", CultureInfo.InvariantCulture));
                    values.Add((double)total);
                }
                chartTitle = "Bar chart - sales per month, " + periodName + " (P)";
            }
            ChartView.ShowBars(chartTitle, labels, values);

            // FREQUENCY POLYGON (daily, monthly, yearly and all time)
            ShowFarePolygon(picked, periodName);
        }
    }


    //  Frequency polygon of the trip fares

    // Groups the trip fares into classes, counts the trips in each class, then draws the frequency polygon.
    // The number of classes comes from Sturges' rule: k = 1 + 3.322 * log10(n).
    private void ShowFarePolygon(List<Trip> list, string periodName)
    {
        if (list.Count == 0)
        {
            Warn("No trip records for this period.");
            return;
        }

        double lowest = (double)list.Min(t => t.Fare);
        double highest = (double)list.Max(t => t.Fare);
        int classes = (int)Math.Ceiling(1 + 3.322 * Math.Log10(list.Count));
        double start = Math.Floor(lowest);
        double width = Math.Floor((highest - start) / classes) + 1;

        // Count how many trips fall in each class (lower limit included, upper limit not).
        int[] counts = new int[classes];
        foreach (Trip trip in list)
        {
            int index = (int)Math.Floor(((double)trip.Fare - start) / width);
            if (index >= classes)
            {
                index = classes - 1;
            }
            counts[index]++;
        }

        // The midpoint of each class is where its point is drawn.
        double[] midpoints = new double[classes];
        for (int i = 0; i < classes; i++)
        {
            double lower = start + i * width;
            midpoints[i] = lower + width / 2;
        }

        ChartView.ShowPolygon("Frequency polygon - trip fares, " + periodName, midpoints, counts, width,
                              "Number of trips", "Fare range (P)");
    }

    //  Peak hours: number of trips per hour of the day

    private void ShowPeakHours()
    {
        ShowMenuHeader("Peak Hours");

        // Peak hours use the trips of the LAST 12 MONTHS: recent enough to match today's riders,
        // and enough trips to show a clear rush-hour pattern. This gives one clear recommendation.
        DateTime from = DateTime.Today.AddMonths(-12);
        List<Trip> list = trips.Where(t => t.TripTime >= from).ToList();
        if (list.Count == 0)
        {
            Warn("No trips in the last 12 months.");
            return;
        }
        string periodText = "last 12 months (" + from.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture) + " to " +
                            DateTime.Today.ToString("MMM dd, yyyy", CultureInfo.InvariantCulture) + ", " + list.Count + " trips)";

        List<string[]> rows = new List<string[]>();
        List<string> labels = new List<string>();
        List<double> values = new List<double>();
        int busiestHour = 0;
        int busiestCount = 0;
        for (int hour = 0; hour < 24; hour++)
        {
            List<Trip> inHour = list.Where(t => t.TripTime.Hour == hour).ToList();
            if (inHour.Count == 0)
            {
                continue;
            }
            rows.Add(new string[] { HourRange(hour),
                                    inHour.Count.ToString(), Money(inHour.Sum(t => t.Fare)) });
            labels.Add(new DateTime(2000, 1, 1, hour, 0, 0).ToString("h tt", CultureInfo.InvariantCulture));
            values.Add(inHour.Count);
            if (inHour.Count > busiestCount)
            {
                busiestCount = inHour.Count;
                busiestHour = hour;
            }
        }
        TableView.Show("Trips per hour, " + periodText, new string[] { "Hour", "Trips", "Sales" }, rows);
        ChartView.ShowBars("Bar chart - number of trips per hour, last 12 months", labels, values);

        // With only a few trips every hour looks the same, so no rush hour can be found.
        int minimumTrips = 20;
        if (list.Count < minimumTrips)
        {
            AnsiConsole.WriteLine();
            Warn("Only " + list.Count + " trip(s) in the last 12 months. At least " + minimumTrips +
                 " are needed to find the rush hours.");
            return;
        }

        // Trips per hour (only hours that have trips) and the average per hour.
        Dictionary<int, int> perHour = new Dictionary<int, int>();
        foreach (Trip trip in list)
        {
            int tripHour = trip.TripTime.Hour;
            if (!perHour.ContainsKey(tripHour))
            {
                perHour[tripHour] = 0;
            }
            perHour[tripHour]++;
        }
        double average = (double)list.Count / perHour.Count;

        // A rush hour must have MORE trips than the average hour.
        // Morning rush: before 12 noon. Afternoon / evening rush: 12 noon onwards.
        int morningHour = -1, morningCount = 0;
        int eveningHour = -1, eveningCount = 0;
        foreach (int hour in perHour.Keys.OrderBy(h => h))
        {
            int count = perHour[hour];
            if (count <= average)
            {
                continue;
            }
            if (hour < 12 && count > morningCount)
            {
                morningCount = count;
                morningHour = hour;
            }
            if (hour >= 12 && count > eveningCount)
            {
                eveningCount = count;
                eveningHour = hour;
            }
        }

        // Slowest hour: fewest trips, and fewer than the average hour.
        int slowHour = -1, slowCount = int.MaxValue;
        foreach (int hour in perHour.Keys.OrderBy(h => h))
        {
            int count = perHour[hour];
            if (count < average && count < slowCount)
            {
                slowCount = count;
                slowHour = hour;
            }
        }

        string eveningName = "evening rush";
        if (eveningHour >= 0 && eveningHour < 15)
        {
            eveningName = "afternoon rush";
        }

        List<string[]> summaryRows = new List<string[]>();
        summaryRows.Add(new string[] { "Average per hour", "-", Num(average) });
        summaryRows.Add(new string[] { "Busiest hour", HourRange(busiestHour), busiestCount.ToString() });
        if (morningHour >= 0)
        {
            summaryRows.Add(new string[] { "Morning rush", HourRange(morningHour), morningCount.ToString() });
        }
        if (eveningHour >= 0)
        {
            summaryRows.Add(new string[] { "Afternoon / evening rush", HourRange(eveningHour), eveningCount.ToString() });
        }
        if (slowHour >= 0)
        {
            summaryRows.Add(new string[] { "Slowest hour", HourRange(slowHour), slowCount.ToString() });
        }
        TableView.Show("Peak hours summary", new string[] { "Item", "Hour", "Trips" }, summaryRows);

        // What the operator can do with this information (made automatically from the counts above).
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[bold]Recommendation:[/]");
        if (morningHour < 0 && eveningHour < 0)
        {
            Say(" - Trips are spread evenly through the day. Keep the same number of buses all day.");
            return;
        }
        if (morningHour >= 0)
        {
            Say(" - Add more buses around " + HourRange(morningHour) + " for the morning rush.");
        }
        if (eveningHour >= 0)
        {
            Say(" - Add more buses around " + HourRange(eveningHour) + " for the " + eveningName + ".");
        }
        if (slowHour >= 0)
        {
            Say(" - Run fewer buses around " + HourRange(slowHour) + " to save fuel and crew time.");
        }
    }

    // Example: 7 -> "7:00 AM - 7:59 AM", 18 -> "6:00 PM - 6:59 PM"
    private string HourRange(int hour)
    {
        DateTime start = new DateTime(2000, 1, 1, hour, 0, 0);
        return start.ToString("h:mm tt", CultureInfo.InvariantCulture) + " - " +
               start.AddMinutes(59).ToString("h:mm tt", CultureInfo.InvariantCulture);
    }


    // Full name of a user, or the username if the account was deleted.
    private string PersonName(string username)
    {
        User? u = FindUser(username);
        if (u == null)
        {
            return username;
        }
        return u.FullName + " (" + u.Role + ")";
    }


    //  ANNOUNCEMENTS, FEEDBACK AND INCIDENT REPORTS (shared by commuter, driver and conductor)

    private string AudienceText(string audience)
    {
        if (audience == "Commuters")
        {
            return "Commuters";
        }
        if (audience == "Staff")
        {
            return "Drivers and conductors";
        }
        return "Everyone";
    }

    // The announcements a user is allowed to see, newest first.
    private List<Announcement> AnnouncementsFor(User user)
    {
        return announcements.Where(a => a.Audience == "All" ||
                                        (a.Audience == "Commuters" && user is Commuter) ||
                                        (a.Audience == "Staff" && (user is Driver || user is Conductor)))
                            .OrderByDescending(a => a.PostedAt).ToList();
    }

    private void ShowAnnouncementsTable(string title, List<Announcement> list)
    {
        List<string[]> rows = new List<string[]>();
        foreach (Announcement a in list)
        {
            rows.Add(new string[] { a.Id.ToString(), a.PostedAt.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture),
                                    AudienceText(a.Audience), a.Message });
        }
        TableView.Show(title, new string[] { "#", "Posted", "For", "Message" }, rows);
    }

    // Shown right after login: the 3 newest announcements for this user.
    private void ShowLatestAnnouncements(User user)
    {
        if (user is Admin)
        {
            return;
        }
        List<Announcement> mine = AnnouncementsFor(user);
        if (mine.Count == 0)
        {
            return;
        }
        List<string> lines = new List<string>();
        foreach (Announcement a in mine.Take(3))
        {
            lines.Add("[grey]" + a.PostedAt.ToString("MMM dd", CultureInfo.InvariantCulture) + "[/]  " + Markup.Escape(a.Message));
        }
        if (mine.Count > 3)
        {
            lines.Add("[grey]... see all in 'Announcements'[/]");
        }
        Panel panel = new Panel(string.Join("\n", lines));
        panel.Header = new PanelHeader("Announcements");
        panel.Border = BoxBorder.Rounded;
        panel.BorderStyle = new Style(Color.Yellow);
        panel.Expand = false;
        AnsiConsole.Write(panel);
    }

    private void ShowReportsTable(string title, List<FeedbackReport> list, bool showSender)
    {
        List<string[]> rows = new List<string[]>();
        foreach (FeedbackReport r in list)
        {
            string reply = r.Reply;
            if (reply == "")
            {
                reply = "-";
            }
            if (showSender)
            {
                rows.Add(new string[] { r.Id.ToString(), r.CreatedAt.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture),
                                        r.Type, PersonName(r.FromUsername), r.BusPlate, r.Message, r.Status, reply });
            }
            else
            {
                rows.Add(new string[] { r.Id.ToString(), r.CreatedAt.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture),
                                        r.Type, r.BusPlate, r.Message, r.Status, reply });
            }
        }
        if (showSender)
        {
            TableView.Show(title, new string[] { "#", "Date", "Type", "From", "Bus", "Message", "Status", "Admin reply" }, rows);
        }
        else
        {
            TableView.Show(title, new string[] { "#", "Date", "Type", "Bus", "Message", "Status", "Admin reply" }, rows);
        }
    }

    // Commuter: feedback or complaint (can be about any bus).
    // Driver / conductor: incident or passenger issue (about their own bus).
    private void SendReport(User from, Bus? ownBus)
    {
        string type;
        string plate = "-";
        if (from is Commuter)
        {
            ShowMenuHeader("Send Feedback / Complaint");
            int t = ChooseOption("Type", new string[] { "Feedback / suggestion", "Complaint" });
            type = "Feedback";
            if (t == 2)
            {
                type = "Complaint";
            }

            if (buses.Count > 0)
            {
                string[] options = new string[buses.Count + 1];
                options[0] = "Not about a specific bus";
                for (int i = 0; i < buses.Count; i++)
                {
                    options[i + 1] = Markup.Escape(buses[i].Plate + " - " + OperatorOf(buses[i]) + " (" + buses[i].RouteCode + ")");
                }
                int pick = ChooseOption("Which bus is it about?", options);
                if (pick > 1)
                {
                    plate = buses[pick - 2].Plate;
                }
            }
        }
        else
        {
            ShowMenuHeader("Report an Incident / Passenger Issue");
            int t = ChooseOption("Type", new string[] { "Incident (accident, breakdown, delay)", "Passenger issue / inquiry" });
            type = "Incident";
            if (t == 2)
            {
                type = "Passenger issue";
            }
            if (ownBus != null)
            {
                plate = ownBus.Plate;
            }
        }

        string message = ReadSafeText("Describe the " + type.ToLower());
        if (message == "")
        {
            Fail("The message cannot be empty.");
            return;
        }

        int id = 1;
        if (reports.Count > 0)
        {
            id = reports.Max(r => r.Id) + 1;
        }
        reports.Add(new FeedbackReport(id, type, from.Username, plate, DateTime.Now, message, "Open", ""));
        SaveData();
        Log("Sent " + type.ToLower() + " report #" + id);
        Success(type + " #" + id + " sent to the admin. Check the reply later in your menu.");
    }

    private void ShowMyReports(User user)
    {
        List<FeedbackReport> mine = reports.Where(r => r.FromUsername == user.Username).OrderByDescending(r => r.CreatedAt).ToList();
        ShowReportsTable("My reports and the admin's replies", mine, false);
    }


    //  DRIVER: bus and route details, direction, passengers, records

    // Runs a category menu (sub-menu): shows its items plus "Back", runs the chosen item,
    // waits for a key, and repeats until "Back" is chosen. Used by the driver, conductor and commuter menus.
    private void RunSubMenu(string title, string[] items, Action<int> runChoice)
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader(title);
                int choice = ChooseMenu(items, "Back");
                if (choice == 0)
                {
                    open = false;
                }
                else
                {
                    runChoice(choice);
                    WaitForBack();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    // "My account" in every role menu: change password or security question.
    private void OpenMyAccount(User user)
    {
        ChangePasswordFor(user);
        WaitForBack();
    }

    private void DriverMenu(User driver)
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("DRIVER MENU");
                int choice = ChooseMenu(new string[]
                {
                    "My bus (details, change direction)",
                    "Trip records (today, all records)",
                    "Announcements and reports",
                    "My account (password, security question)"
                });

                switch (choice)
                {
                    case 1:
                        RunSubMenu("DRIVER > MY BUS", new string[]
                        {
                            "My bus, route and profile details",
                            "Change bus direction (end of trip)"
                        }, c =>
                        {
                            Bus? bus = FindBusOf(driver);
                            if (bus == null) { Warn("You are not assigned to a bus yet. Ask the admin."); return; }
                            if (c == 1) { ShowBusDetails(bus); }
                            else { DriverChangeDirection(bus); }
                        });
                        break;
                    case 2:
                        RunSubMenu("DRIVER > TRIP RECORDS", new string[]
                        {
                            "Today's passengers on my bus",
                            "All trip records of my bus"
                        }, c =>
                        {
                            Bus? bus = FindBusOf(driver);
                            if (bus == null) { Warn("You are not assigned to a bus yet. Ask the admin."); return; }
                            if (c == 1) { ShowBusSalesToday(bus); }
                            else { ShowBusRecords(bus); }
                        });
                        break;
                    case 3:
                        RunSubMenu("DRIVER > ANNOUNCEMENTS AND REPORTS", new string[]
                        {
                            "Announcements",
                            "Report an incident",
                            "My reports and replies"
                        }, c =>
                        {
                            if (c == 1) { ShowAnnouncementsTable("Announcements", AnnouncementsFor(driver)); }
                            else if (c == 2) { SendReport(driver, FindBusOf(driver)); }
                            else { ShowMyReports(driver); }
                        });
                        break;
                    case 4: OpenMyAccount(driver); break;
                    case 0: open = false; break;
                }

                if (choice >= 1 && choice <= 3)
                {
                    ClearScreen();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    // End of a trip: the bus turns around at the terminal and everyone gets off.
    private void DriverChangeDirection(Bus bus)
    {
        Route? route = FindRoute(bus.RouteCode);
        if (route == null)
        {
            Warn("Your bus has no route.");
            return;
        }
        int gotOff = bus.OnBoard;
        bus.GoingForward = !bus.GoingForward;
        bus.OnBoard = 0; // everyone gets off at the terminal
        SaveData();
        Log("Changed direction of bus " + bus.Plate);
        Success("Bus " + bus.Plate + " is now heading " + route.DirectionName(bus.GoingForward) +
                " to " + route.Terminal(bus.GoingForward) + ".");
        Say(gotOff + " passenger(s) got off at the terminal. All " + bus.Capacity + " seats are free again.");
    }


    //  CONDUCTOR / COLLECTOR: payment (card fare, cash fare, load balance), remittance

    private void ConductorMenu(User conductor)
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("CONDUCTOR MENU");
                int choice = ChooseMenu(new string[]
                {
                    "Collect fares (card tap, cash)",
                    "Commuter services (register, load balance)",
                    "My bus and sales (details, today's sales, remittance)",
                    "Announcements and reports",
                    "My account (password, security question)"
                });

                switch (choice)
                {
                    case 1:
                        RunSubMenu("CONDUCTOR > COLLECT FARES", new string[]
                        {
                            "Collect fare: passenger taps card",
                            "Cash fare (passenger without a card)"
                        }, c =>
                        {
                            Bus? bus = FindBusOf(conductor);
                            if (bus == null) { Warn("You are not assigned to a bus yet. Ask the admin."); return; }
                            if (c == 1) { ConductorCardPayment(bus); }
                            else { ConductorCashFare(bus); }
                        });
                        break;
                    case 2:
                        RunSubMenu("CONDUCTOR > COMMUTER SERVICES", new string[]
                        {
                            "Register new commuter (account + card)",
                            "Load balance (cash-in)"
                        }, c =>
                        {
                            if (c == 1) { ConductorRegisterCommuter(); }
                            else { ConductorLoadBalance(conductor); }
                        });
                        break;
                    case 3:
                        RunSubMenu("CONDUCTOR > MY BUS AND SALES", new string[]
                        {
                            "My bus, route and crew details",
                            "Today's passengers and sales on my bus",
                            "Daily remittance report"
                        }, c =>
                        {
                            Bus? bus = FindBusOf(conductor);
                            if (c == 3) { ShowRemittance(conductor, bus); return; }
                            if (bus == null) { Warn("You are not assigned to a bus yet. Ask the admin."); return; }
                            if (c == 1) { ShowBusDetails(bus); }
                            else { ShowBusSalesToday(bus); }
                        });
                        break;
                    case 4:
                        RunSubMenu("CONDUCTOR > ANNOUNCEMENTS AND REPORTS", new string[]
                        {
                            "Announcements",
                            "Report an incident / passenger issue",
                            "My reports and replies"
                        }, c =>
                        {
                            if (c == 1) { ShowAnnouncementsTable("Announcements", AnnouncementsFor(conductor)); }
                            else if (c == 2) { SendReport(conductor, FindBusOf(conductor)); }
                            else { ShowMyReports(conductor); }
                        });
                        break;
                    case 5: OpenMyAccount(conductor); break;
                    case 0: open = false; break;
                }

                if (choice >= 1 && choice <= 4)
                {
                    ClearScreen();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }

    // The conductor loads money onto a passenger's card and prints a receipt.
    private void ConductorLoadBalance(User conductor)
    {
        ShowMenuHeader("Load Balance (cash-in)");
        Card? target = FindCard(ReadText("Card ID"));
        if (target == null)
        {
            Fail("Card not found. Register the passenger first.");
            return;
        }
        Say(target.HolderName + " (" + target.TypeName + ") - Balance: " + Money(target.Balance));
        DoLoadBalance(target, conductor.Username, true);
    }

    // One line that tells the conductor which bus, route and direction the fare is for.
    // Only this route's stops are shown, because the bus runs on this route only.
    private void ShowBusLine(Bus bus, Route route)
    {
        AnsiConsole.MarkupLine("[bold yellow]Bus " + Markup.Escape(bus.Plate) + "[/] · " + Markup.Escape(route.Name) +
                               " · now heading [bold]" + Markup.Escape(route.DirectionName(bus.GoingForward)) +
                               "[/] to " + Markup.Escape(route.Terminal(bus.GoingForward)) +
                               " · [grey]" + bus.OnBoard + "/" + bus.Capacity + " seats taken[/]");
    }

    // The conductor collects the fare from a passenger's card on the conductor's own bus.
    private void ConductorCardPayment(Bus bus)
    {
        ShowMenuHeader("Collect Fare: Passenger Taps Card");
        Route? route = FindRoute(bus.RouteCode);
        if (route == null || route.Stops.Count < 2)
        {
            Fail("Your bus has no valid route.");
            return;
        }
        ShowBusLine(bus, route);

        Card? card = FindCard(ReadText("Passenger's card ID"));
        if (card == null)
        {
            Fail("Card not found. Register the passenger first.");
            return;
        }
        Say(card.HolderName + " (" + card.TypeName + ") - Balance: " + Money(card.Balance));
        ProcessTap(card, route, bus);
    }

    // A passenger with no card pays the fare in cash. No card or account is used,
    // so the trip is saved under the card ID "CASH". It counts in the sales reports.
    private void ConductorCashFare(Bus bus)
    {
        ShowMenuHeader("Cash Fare (passenger without a card)");
        Route? route = FindRoute(bus.RouteCode);
        if (route == null || route.Stops.Count < 2)
        {
            Fail("Your bus has no valid route.");
            return;
        }
        ShowBusLine(bus, route);
        if (bus.OnBoard >= bus.Capacity)
        {
            Fail("Bus " + bus.Plate + " is full (" + bus.Capacity + " seats). No more passengers can board.");
            return;
        }

        ShowStops(route);
        int boardingNo = ReadInt("Boarding stop number", 1, route.Stops.Count);
        int destinationNo = ReadInt("Destination stop number", 1, route.Stops.Count);
        if (boardingNo == destinationNo)
        {
            Fail("Boarding and destination cannot be the same stop.");
            return;
        }

        int type = ChooseOption("Passenger type", PassengerTypes.MenuOptions);

        Stop boarding = route.Stops[boardingNo - 1];
        Stop destination = route.Stops[destinationNo - 1];
        double distance = route.GetDistance(boarding, destination);
        decimal baseFare = calculator.ComputeBaseFare(distance);

        Card fareRule = PassengerTypes.Make(type, "CASH", "Cash passenger", 0m);
        decimal fare = fareRule.ComputeFare(baseFare);

        AnsiConsole.MarkupLine("Fare to collect: [bold green]" + Money(fare) + "[/] (" + fareRule.TypeName + ", " + Km(distance) + " km)");
        decimal cash = ReadAmount("Cash received (P)");
        if (cash < fare)
        {
            Fail("Not enough cash. Trip not recorded.");
            return;
        }

        bool tripIsForward = destinationNo > boardingNo;
        trips.Add(new Trip("CASH", bus.Plate, route.Code, boarding.Name, destination.Name,
                           route.DirectionName(tripIsForward), distance, fare, fareRule.TypeName));
        bus.OnBoard++;
        SaveData();
        Log("Cash fare " + Money(fare) + " on bus " + bus.Plate);
        Success("Cash fare recorded. Seats taken: " + bus.OnBoard + "/" + bus.Capacity);

        List<string[]> items = new List<string[]>();
        items.Add(new string[] { "Bus", bus.Plate + " (" + OperatorOf(bus) + ")" });
        items.Add(new string[] { "Route", route.Name });
        items.Add(new string[] { "From", boarding.Name });
        items.Add(new string[] { "To", destination.Name });
        items.Add(new string[] { "Direction", route.DirectionName(tripIsForward) });
        items.Add(new string[] { "Distance", Km(distance) + " km" });
        items.Add(new string[] { "-" });
        AddFareLines(items, fareRule.TypeName, baseFare, fare);
        items.Add(new string[] { "-" });
        items.Add(new string[] { "Paid by", "Cash" });
        items.Add(new string[] { "Cash received", Money(cash) });
        items.Add(new string[] { "Change", Money(cash - fare) });
        IssueReceipt("Fare Receipt - Cash", items, "Thank you. Have a safe trip!", true);
        Dim("Tip: offer the passenger a card ('Register new commuter') so next time they can just tap to pay.");
    }

    // DAILY REMITTANCE: the cash the conductor collected today and must hand over to the bus operator.
    private void ShowRemittance(User conductor, Bus? bus)
    {
        DateTime today = DateTime.Today;
        ShowMenuHeader("Daily Remittance Report - " + today.ToString("MMMM dd, yyyy", CultureInfo.InvariantCulture));

        List<Trip> cashFares = new List<Trip>();
        List<Trip> cardFares = new List<Trip>();
        if (bus != null)
        {
            cashFares = trips.Where(t => t.BusPlate == bus.Plate && t.TripTime.Date == today && t.CardId == "CASH").ToList();
            cardFares = trips.Where(t => t.BusPlate == bus.Plate && t.TripTime.Date == today && t.CardId != "CASH").ToList();
        }
        else
        {
            Warn("You are not assigned to a bus, so no cash fares can be counted. Only your card loads are shown.");
        }
        List<LoadRecord> myLoads = loads.Where(l => l.LoadedBy == conductor.Username && l.LoadTime.Date == today && l.Method == "Cash").ToList();

        decimal cashFareTotal = cashFares.Sum(t => t.Fare);
        decimal loadTotal = myLoads.Sum(l => l.Amount);

        List<string[]> rows = new List<string[]>();
        rows.Add(new string[] { "Cash fares collected", cashFares.Count.ToString(), Money(cashFareTotal) });
        rows.Add(new string[] { "Card loads (cash-in)", myLoads.Count.ToString(), Money(loadTotal) });
        rows.Add(new string[] { "TOTAL CASH TO REMIT", "", Money(cashFareTotal + loadTotal) });
        TableView.Show("Cash to remit - " + conductor.FullName, new string[] { "Item", "Count", "Amount" }, rows);
        Dim(" Card fares today: " + cardFares.Count + " tap(s), " + Money(cardFares.Sum(t => t.Fare)) +
            ". These are paid from card balances, so they are not cash.");

        List<string[]> loadRows = new List<string[]>();
        foreach (LoadRecord l in myLoads.OrderBy(x => x.LoadTime))
        {
            Card? card = FindCard(l.CardId);
            string holder = "-";
            if (card != null)
            {
                holder = card.HolderName;
            }
            loadRows.Add(new string[] { l.LoadTime.ToString("h:mm tt", CultureInfo.InvariantCulture), l.CardId, holder, Money(l.Amount) });
        }
        TableView.Show("Card loads you collected today", new string[] { "Time", "Card", "Holder", "Amount" }, loadRows);
    }

    private void ConductorRegisterCommuter()
    {
        ShowMenuHeader("Register New Commuter");
        string username = ReadSafeText("Choose a username for the passenger");
        if (username == "" || FindUser(username) != null)
        {
            Fail("Username is empty or already taken.");
            return;
        }
        string password = ReadPassword("Choose a password (min 4 characters)");
        if (password.Length < 4 || password.Contains(','))
        {
            Fail("Password too short or contains a comma.");
            return;
        }
        string fullName = ReadSafeText("Passenger's full name");
        if (fullName == "")
        {
            Fail("Name cannot be empty.");
            return;
        }
        int type = ChooseOption("Card type", PassengerTypes.MenuOptions);
        Dim("Let the passenger choose a security question, so they can reset their password themselves.");
        string[] security = AskSecurityQuestion();

        Card card = CreateCard(fullName, type, 0m);
        Commuter commuter = new Commuter(username, password, fullName, card.CardId);
        commuter.SecurityQuestion = security[0];
        commuter.SecurityAnswer = User.CleanAnswer(security[1]);
        users.Add(commuter);
        SaveData();
        Log("Registered commuter '" + username + "' (card " + card.CardId + ")");
        Success("Registered " + fullName + ". Card ID: " + card.CardId + " (" + card.TypeName + "). Balance: " + Money(card.Balance));
        Say("The passenger can log in as '" + username + "' to check their balance and trips.");
        Say("Use 'Load balance (cash-in)' to add the passenger's cash.");
    }


    //  COMMUTER: register (sign up on the start screen), card, routes, fare estimator, history

    // View route: pick a route to see its stops and the buses that run on it.
    private void CommuterViewRoutes()
    {
        if (routes.Count == 0)
        {
            Warn("No routes available.");
            return;
        }
        ShowRoutes();
        int pick = ReadInt("Choose a route number to see its stops and buses", 1, routes.Count);
        Route route = routes[pick - 1];
        ShowStops(route);
        ShowBusesTable(route.Code);
    }

    // FARE ESTIMATOR: shows the fare between 2 stops without charging the card.
    private void FareEstimator(Card? card)
    {
        ShowMenuHeader("Fare Estimator (no charge)");
        Route? route = PickRoute();
        if (route == null)
        {
            return;
        }
        if (route.Stops.Count < 2)
        {
            Fail("This route has no stops.");
            return;
        }
        ShowStops(route);
        int fromNo = ReadInt("From stop number", 1, route.Stops.Count);
        int toNo = ReadInt("To stop number", 1, route.Stops.Count);
        if (fromNo == toNo)
        {
            Fail("The two stops cannot be the same.");
            return;
        }

        Stop from = route.Stops[fromNo - 1];
        Stop to = route.Stops[toNo - 1];
        double distance = route.GetDistance(from, to);
        decimal baseFare = calculator.ComputeBaseFare(distance);
        decimal regularFare = new RegularCard("-", "-", 0m).ComputeFare(baseFare);
        decimal discountedFare = new DiscountedCard("-", "-", 0m, "Student").ComputeFare(baseFare);

        List<string[]> rows = new List<string[]>();
        rows.Add(new string[] { "Trip", from.Name + " to " + to.Name });
        rows.Add(new string[] { "Distance", Km(distance) + " km" });
        rows.Add(new string[] { "Regular fare", Money(regularFare) });
        rows.Add(new string[] { "Student / Senior Citizen / PWD fare (20% off)", Money(discountedFare) });
        TableView.Show("Fare estimate", new string[] { "Item", "Value" }, rows);

        if (distance <= calculator.BaseKm)
        {
            Dim(" Fare = base fare " + Money(calculator.BaseFare) + " (the trip is " + Km(calculator.BaseKm) + " km or less)");
        }
        else
        {
            Dim(" Fare = " + Money(calculator.BaseFare) + " + (" + Km(distance) + " - " + Km(calculator.BaseKm) + ") km x " +
                Money(calculator.PerExtraKm) + " = " + Money(baseFare));
        }

        if (card != null)
        {
            decimal myFare = card.ComputeFare(baseFare);
            AnsiConsole.WriteLine();
            Say("Your fare (" + card.TypeName + "): " + Money(myFare) + "   Your balance: " + Money(card.Balance));
            if (card.Balance < myFare)
            {
                Warn("Your balance is not enough for this trip. Please load " + Money(myFare - card.Balance) + " or more.");
            }
            else
            {
                Success("Your balance is enough for this trip.");
            }
        }
    }

    private void CommuterTripHistory(Card card)
    {
        ShowMenuHeader("My Trip and Payment History");
        int choice = ChooseOption("Show", new string[] { "All my trips (newest first)", "My trips in one month", "My spending per month", "My card loads (payments)" });
        List<Trip> mine = trips.Where(t => t.CardId.Equals(card.CardId, StringComparison.OrdinalIgnoreCase))
                               .OrderByDescending(t => t.TripTime).ToList();

        if (choice == 1)
        {
            ShowTripTable("All my trips (newest first)", mine, false);
            AnsiConsole.MarkupLine("\n Total trips: [bold]" + mine.Count + "[/]    Total spent: [bold green]" + Money(mine.Sum(t => t.Fare)) + "[/]");
        }
        else if (choice == 2)
        {
            DateTime month = ReadDate("Month (yyyy-MM, Enter = this month)", "yyyy-MM", DateTime.Today);
            List<Trip> inMonth = mine.Where(t => t.TripTime.Year == month.Year && t.TripTime.Month == month.Month).ToList();
            ShowTripTable("My trips - " + month.ToString("MMMM yyyy", CultureInfo.InvariantCulture), inMonth, false);
            AnsiConsole.MarkupLine("\n Trips: [bold]" + inMonth.Count + "[/]    Spent: [bold green]" + Money(inMonth.Sum(t => t.Fare)) + "[/]");
        }
        else if (choice == 4)
        {
            List<LoadRecord> myLoads = loads.Where(l => l.CardId == card.CardId).OrderByDescending(l => l.LoadTime).ToList();
            List<string[]> loadRows = new List<string[]>();
            int n = 0;
            foreach (LoadRecord l in myLoads)
            {
                n++;
                loadRows.Add(new string[] { n.ToString(), l.LoadTime.ToString("yyyy-MM-dd h:mm tt", CultureInfo.InvariantCulture),
                                            Money(l.Amount), l.Method, l.Reference, PersonName(l.LoadedBy) });
            }
            ShowPaged("My card loads (newest first)", new string[] { "#", "Date/Time", "Amount", "Paid with", "Reference no.", "Loaded by" }, loadRows);
            AnsiConsole.MarkupLine("\n Total loads: [bold]" + myLoads.Count + "[/]    Total loaded: [bold green]" +
                                   Money(myLoads.Sum(l => l.Amount)) + "[/]    Current balance: [bold]" + Money(card.Balance) + "[/]");
        }
        else
        {
            List<string[]> rows = new List<string[]>();
            List<string> labels = new List<string>();
            List<double> values = new List<double>();
            List<IGrouping<string, Trip>> months = mine.GroupBy(t => t.TripTime.ToString("yyyy-MM", CultureInfo.InvariantCulture))
                                                       .OrderBy(g => g.Key).ToList();
            foreach (var g in months)
            {
                rows.Add(new string[] { g.Key, g.Count().ToString(), Money(g.Sum(t => t.Fare)) });
            }
            // The bar chart shows the last 12 months that have trips.
            foreach (var g in months.Skip(Math.Max(0, months.Count - 12)))
            {
                labels.Add(g.Key);
                values.Add((double)g.Sum(t => t.Fare));
            }
            TableView.Show("My spending per month", new string[] { "Month", "Trips", "Spent" }, rows);
            ChartView.ShowBars("Bar chart - my spending, last 12 months with trips (P)", labels, values);
        }
    }

    private void CommuterMenu(Commuter commuter)
    {
        bool open = true;
        while (open)
        {
            try
            {
                ShowMenuHeader("COMMUTER MENU");
                int choice = ChooseMenu(new string[]
                {
                    "My card (balance, load, trip and payment history)",
                    "Ride (routes, fare estimator)",
                    "Announcements and feedback",
                    "My account (password, security question)"
                });

                switch (choice)
                {
                    case 1:
                        RunSubMenu("COMMUTER > MY CARD", new string[]
                        {
                            "My card and balance",
                            "Load balance",
                            "My trip and payment history"
                        }, c =>
                        {
                            Card? card = FindCard(commuter.CardId);
                            if (card == null) { Fail("Your card was not found. Please see the conductor or admin."); return; }
                            if (c == 1) { ShowCardVisual(card); }
                            else if (c == 2) { ShowMenuHeader("Load Balance"); DoLoadBalance(card, commuter.Username, false); }
                            else { CommuterTripHistory(card); }
                        });
                        break;
                    case 2:
                        RunSubMenu("COMMUTER > RIDE", new string[]
                        {
                            "View routes, stops and buses",
                            "Fare estimator"
                        }, c =>
                        {
                            if (c == 1) { CommuterViewRoutes(); }
                            else { FareEstimator(FindCard(commuter.CardId)); }
                        });
                        break;
                    case 3:
                        RunSubMenu("COMMUTER > ANNOUNCEMENTS AND FEEDBACK", new string[]
                        {
                            "Announcements",
                            "Send feedback / complaint",
                            "My feedback and replies"
                        }, c =>
                        {
                            if (c == 1) { ShowAnnouncementsTable("Announcements", AnnouncementsFor(commuter)); }
                            else if (c == 2) { SendReport(commuter, null); }
                            else { ShowMyReports(commuter); }
                        });
                        break;
                    case 4: OpenMyAccount(commuter); break;
                    case 0: open = false; break;
                }

                if (choice >= 1 && choice <= 3)
                {
                    ClearScreen();
                }
            }
            catch (OperationCanceledException)
            {
                ClearScreen();
                Warn("Cancelled. Back to the menu.");
            }
        }
    }
}

class Program
{
    static void Main()
    {
        // Needed so the table borders and boxes draw correctly on the Windows console.
        Console.OutputEncoding = Encoding.UTF8;

        AnsiConsole.MarkupLine("[grey]Data files are saved in: " + Markup.Escape(AppContext.BaseDirectory) + "[/]");
        DataStore store = new DataStore();
        BusFareSystem system = new BusFareSystem(store);
        system.LoadData();
        system.Run();
    }
}