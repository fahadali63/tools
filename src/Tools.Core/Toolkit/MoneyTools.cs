using System.Globalization;
using System.Text;

namespace Tools.Core.Toolkit;

/// <summary>Money, marketing and health calculators. Amounts have no currency so they work anywhere.</summary>
public static class MoneyTools
{
    public const string Category = "Money";
    public const string Marketing = "Marketing";
    public const string Health = "Health";

    private static ToolParam Num(string name, string label, string def, double? min = 0, double? max = null) =>
        new(name, label, ParamType.Number, def, Min: min, Max: max);

    private static ToolParam Rate(string def = "8") => Num("rate", "Yearly rate (%)", def, 0, 1000);
    private static ToolParam Years(string def = "10") => Num("years", "Years", def, 0, 100);

    /// <summary>Monthly payment for a loan: P r / (1 - (1 + r)^-n), or P / n with no interest.</summary>
    public static double Payment(double principal, double yearlyRate, int months)
    {
        if (months <= 0) throw new ToolException("The term must be at least one month.");
        var r = yearlyRate / 100 / 12;
        return r == 0 ? principal / months : principal * r / (1 - Math.Pow(1 + r, -months));
    }

    /// <summary>Year-by-year balance of a loan.</summary>
    public static string Schedule(double principal, double yearlyRate, int months, double payment)
    {
        var sb = new StringBuilder("Year | Interest | Principal | Balance\n");
        var balance = principal;
        var r = yearlyRate / 100 / 12;
        double yi = 0, yp = 0;
        for (var m = 1; m <= months; m++)
        {
            var interest = balance * r;
            var paid = Math.Min(payment - interest, balance);
            balance -= paid;
            yi += interest; yp += paid;
            if (m % 12 == 0 || m == months)
            {
                sb.Append(CultureInfo.InvariantCulture, $"{(m + 11) / 12} | {Fmt.Money(yi)} | {Fmt.Money(yp)} | {Fmt.Money(Math.Max(0, balance))}\n");
                yi = yp = 0;
            }
        }
        return sb.ToString().TrimEnd();
    }

    private static string Loan(double principal, double rate, int months, bool table)
    {
        var pay = Payment(principal, rate, months);
        var total = pay * months;
        var report = Fmt.Report(("Monthly payment", Fmt.Money(pay)), ("Total interest", Fmt.Money(total - principal)), ("Total paid", Fmt.Money(total)),
            ("Payments", months.ToString(CultureInfo.InvariantCulture)));
        return table ? report + "\n\n" + Schedule(principal, rate, months, pay) : report;
    }

    public static IEnumerable<ITool> All()
    {
        var table = new ToolParam("table", "Show yearly table", ParamType.Bool, "true");
        foreach (var (id, name) in new[] { ("loan-calculator", "Loan calculator"), ("emi-calculator", "EMI calculator") })
            yield return new GeneratorTool(id, name, Category, a => Loan(a.Number("amount"), a.Number("rate"), a.Int("months"), a.Bool("table")),
                Num("amount", "Loan amount", "100000"), Rate("12"), Num("months", "Term (months)", "60", 1, 1200), table);

        yield return new GeneratorTool("mortgage-calculator", "Mortgage calculator", Category, a =>
        {
            var price = a.Number("price");
            var down = price * a.Number("down") / 100;
            var loan = price - down;
            var months = a.Int("years") * 12;
            var pay = Payment(loan, a.Number("rate"), months);
            var extras = (a.Number("tax") + a.Number("insurance")) / 12;
            return Fmt.Report(("Loan amount", Fmt.Money(loan)), ("Down payment", Fmt.Money(down)), ("Monthly loan payment", Fmt.Money(pay)),
                ("Monthly tax and insurance", Fmt.Money(extras)), ("Monthly total", Fmt.Money(pay + extras)),
                ("Total interest", Fmt.Money(pay * months - loan)), ("Total of loan payments", Fmt.Money(pay * months)))
                + (a.Bool("table") ? "\n\n" + Schedule(loan, a.Number("rate"), months, pay) : "");
        }, Num("price", "Home price", "400000"), Num("down", "Down payment (%)", "20", 0, 100), Rate("6.5"), Num("years", "Term (years)", "30", 1, 50),
           Num("tax", "Property tax per year", "0"), Num("insurance", "Insurance per year", "0"), table);

        yield return new GeneratorTool("simple-interest", "Simple interest", Category, a =>
        {
            var interest = a.Number("principal") * a.Number("rate") / 100 * a.Number("years");
            return Fmt.Report(("Interest", Fmt.Money(interest)), ("Total", Fmt.Money(a.Number("principal") + interest)));
        }, Num("principal", "Amount", "10000"), Rate("5"), Years("3"));

        yield return new GeneratorTool("compound-interest", "Compound interest", Category, a =>
        {
            double p = a.Number("principal"), rate = a.Number("rate") / 100, monthly = a.Number("monthly");
            var n = int.Parse(a.Choice("compounding"), CultureInfo.InvariantCulture);
            var years = a.Number("years");
            var sb = new StringBuilder("Year | Balance | Interest so far\n");
            double balance = p, deposits = p;
            var steps = (int)Math.Round(years * 12);
            for (var m = 1; m <= steps; m++)
            {
                // Interest is added n times a year; deposits go in monthly.
                balance += monthly;
                deposits += monthly;
                if (n == 365) balance *= Math.Pow(1 + rate / 365, 365.0 / 12);
                else if (m % (12 / n) == 0) balance *= 1 + rate / n;
                if (m % 12 == 0) sb.Append(CultureInfo.InvariantCulture, $"{m / 12} | {Fmt.Money(balance)} | {Fmt.Money(balance - deposits)}\n");
            }
            return Fmt.Report(("Final balance", Fmt.Money(balance)), ("Total deposited", Fmt.Money(deposits)), ("Interest earned", Fmt.Money(balance - deposits)))
                   + "\n\n" + sb.ToString().TrimEnd();
        }, Num("principal", "Starting amount", "10000"), Rate("7"), Years("10"),
           new ToolParam("compounding", "Interest added per year", ParamType.Choice, "12", ["1", "2", "4", "12", "365"]),
           Num("monthly", "Added every month", "0"));

        yield return new GeneratorTool("sip-calculator", "SIP calculator", Category, a =>
        {
            double monthly = a.Number("monthly"), i = a.Number("rate") / 100 / 12;
            var n = (int)Math.Round(a.Number("years") * 12);
            var value = i == 0 ? monthly * n : monthly * ((Math.Pow(1 + i, n) - 1) / i) * (1 + i);
            var invested = monthly * n;
            return Fmt.Report(("Invested", Fmt.Money(invested)), ("Estimated returns", Fmt.Money(value - invested)), ("Total value", Fmt.Money(value)));
        }, Num("monthly", "Monthly investment", "5000"), Rate("12"), Years("10"));

        yield return new GeneratorTool("cagr-calculator", "CAGR calculator", Category, a =>
        {
            double start = a.Number("start"), end = a.Number("end"), years = a.Number("years");
            if (start <= 0 || years <= 0) throw new ToolException("The start value and years must be more than 0.");
            return Fmt.Report(("CAGR", Fmt.Pct((Math.Pow(end / start, 1 / years) - 1) * 100)), ("Total growth", Fmt.Pct((end / start - 1) * 100)));
        }, Num("start", "Start value", "10000"), Num("end", "End value", "20000"), Years("5"));

        yield return new GeneratorTool("inflation-calculator", "Inflation calculator", Category, a =>
        {
            double amount = a.Number("amount"), f = Math.Pow(1 + a.Number("rate") / 100, a.Number("years"));
            return Fmt.Report(("Same things will cost", Fmt.Money(amount * f)), ("Today's money will buy what this buys now", Fmt.Money(amount / f)),
                ("Prices rise by", Fmt.Pct((f - 1) * 100)));
        }, Num("amount", "Amount today", "1000"), Rate("3"), Years("10"));

        yield return new GeneratorTool("savings-goal", "Savings goal", Category, a =>
        {
            double goal = a.Number("goal"), now = a.Number("current"), i = a.Number("rate") / 100 / 12;
            var n = (int)Math.Round(a.Number("years") * 12);
            if (n <= 0) throw new ToolException("Set how long you have.");
            var grown = now * Math.Pow(1 + i, n);
            var needed = goal - grown;
            var monthly = needed <= 0 ? 0 : i == 0 ? needed / n : needed * i / (Math.Pow(1 + i, n) - 1);
            return Fmt.Report(("Save every month", Fmt.Money(monthly)), ("Your savings grow to", Fmt.Money(grown)), ("Total you put in", Fmt.Money(now + monthly * n)));
        }, Num("goal", "Goal", "50000"), Num("current", "Saved already", "5000"), Rate("5"), Years("5"));

        yield return new GeneratorTool("salary-calculator", "Salary calculator", Category, a =>
        {
            double amount = a.Number("amount"), hours = a.Number("hours"), weeks = a.Number("weeks");
            var yearly = a.Choice("per") switch
            {
                "hour" => amount * hours * weeks, "day" => amount * 5 * weeks, "week" => amount * weeks, "month" => amount * 12, _ => amount,
            };
            return Fmt.Report(("Yearly", Fmt.Money(yearly)), ("Monthly", Fmt.Money(yearly / 12)), ("Weekly", Fmt.Money(yearly / weeks)),
                ("Daily (5-day week)", Fmt.Money(yearly / weeks / 5)), ("Hourly", Fmt.Money(yearly / weeks / hours)));
        }, Num("amount", "Pay", "50000"), new ToolParam("per", "Per", ParamType.Choice, "year", ["hour", "day", "week", "month", "year"]),
           Num("hours", "Hours per week", "40", 1, 168), Num("weeks", "Weeks worked per year", "52", 1, 52));

        yield return new GeneratorTool("freelance-rate-calculator", "Freelance rate calculator", Category, a =>
        {
            double income = a.Number("income"), costs = a.Number("costs"), tax = a.Number("tax") / 100;
            var weeks = 52 - a.Number("weeksOff");
            var hours = a.Number("hours") * weeks;
            if (hours <= 0 || tax >= 1) throw new ToolException("Check the hours, weeks off and tax.");
            var gross = (income / (1 - tax)) + costs;
            return Fmt.Report(("Hourly rate", Fmt.Money(gross / hours)), ("Day rate (8 hours)", Fmt.Money(gross / hours * 8)), ("Yearly revenue needed", Fmt.Money(gross)),
                ("Billable hours a year", Fmt.N(hours, 0)));
        }, Num("income", "Take-home pay wanted per year", "60000"), Num("costs", "Business costs per year", "6000"), Num("tax", "Tax (%)", "25", 0, 99),
           Num("hours", "Billable hours per week", "25", 1, 100), Num("weeksOff", "Weeks off per year", "6", 0, 51));

        yield return new GeneratorTool("discount-calculator", "Discount calculator", Category, a =>
        {
            double price = a.Number("price"), d1 = a.Number("discount") / 100, d2 = a.Number("extra") / 100;
            var final = price * (1 - d1) * (1 - d2);
            return Fmt.Report(("Final price", Fmt.Money(final)), ("You save", Fmt.Money(price - final)), ("Total discount", Fmt.Pct((1 - final / Math.Max(price, 1e-12)) * 100)));
        }, Num("price", "Price", "80"), Num("discount", "Discount (%)", "25", 0, 100), Num("extra", "Extra discount (%)", "0", 0, 100));

        yield return new GeneratorTool("tip-calculator", "Tip calculator", Category, a =>
        {
            double bill = a.Number("bill"), tip = bill * a.Number("tip") / 100;
            var people = Math.Max(1, a.Int("people"));
            return Fmt.Report(("Tip", Fmt.Money(tip)), ("Total", Fmt.Money(bill + tip)), ("Each person pays", Fmt.Money((bill + tip) / people)), ("Tip each", Fmt.Money(tip / people)));
        }, Num("bill", "Bill", "120"), Num("tip", "Tip (%)", "15", 0, 100), Num("people", "People", "1", 1, 1000));

        yield return new GeneratorTool("split-bill", "Split the bill", Category, a =>
        {
            double total = a.Number("total") * (1 + a.Number("tip") / 100);
            var people = Math.Max(1, a.Int("people"));
            var each = Math.Floor(total / people * 100) / 100;
            var last = total - each * (people - 1);
            return Fmt.Report(("Total with tip", Fmt.Money(total)), ("Each person", Fmt.Money(each)), (people > 1 ? "Last person (covers the rounding)" : "You pay", Fmt.Money(last)));
        }, Num("total", "Bill", "250"), Num("people", "People", "4", 1, 1000), Num("tip", "Tip (%)", "0", 0, 100));

        yield return new GeneratorTool("vat-calculator", "VAT and sales tax calculator", Category, a =>
        {
            double amount = a.Number("amount"), rate = a.Number("rate") / 100;
            var (net, gross) = a.Choice("mode") == "add" ? (amount, amount * (1 + rate)) : (amount / (1 + rate), amount);
            return Fmt.Report(("Without tax", Fmt.Money(net)), ("Tax", Fmt.Money(gross - net)), ("With tax", Fmt.Money(gross)));
        }, Num("amount", "Amount", "100"), Num("rate", "Tax rate (%)", "20", 0, 100),
           new ToolParam("mode", "The amount is", ParamType.Choice, "add", ["add", "remove"]));

        yield return new GeneratorTool("markup-calculator", "Markup calculator", Category, a =>
        {
            double cost = a.Number("cost"), price = cost * (1 + a.Number("markup") / 100);
            return Fmt.Report(("Selling price", Fmt.Money(price)), ("Profit", Fmt.Money(price - cost)), ("Margin", price == 0 ? "0%" : Fmt.Pct((price - cost) / price * 100)));
        }, Num("cost", "Cost", "40"), Num("markup", "Markup (%)", "50", 0, 100000));

        yield return new GeneratorTool("profit-margin", "Profit margin", Category, a =>
        {
            double cost = a.Number("cost"), price = a.Number("price");
            if (price == 0) throw new ToolException("The price can't be 0.");
            return Fmt.Report(("Profit", Fmt.Money(price - cost)), ("Margin", Fmt.Pct((price - cost) / price * 100)), ("Markup", cost == 0 ? "n/a" : Fmt.Pct((price - cost) / cost * 100)));
        }, Num("cost", "Cost", "40"), Num("price", "Selling price", "60"));

        yield return new GeneratorTool("break-even-calculator", "Break-even calculator", Category, a =>
        {
            double fixedCosts = a.Number("fixed"), price = a.Number("price"), variable = a.Number("variable");
            if (price <= variable) throw new ToolException("The price must be higher than the cost per unit, or you never break even.");
            var units = fixedCosts / (price - variable);
            return Fmt.Report(("Units to break even", Fmt.N(Math.Ceiling(units), 0)), ("Revenue at break-even", Fmt.Money(Math.Ceiling(units) * price)),
                ("Contribution per unit", Fmt.Money(price - variable)));
        }, Num("fixed", "Fixed costs", "10000"), Num("price", "Price per unit", "50"), Num("variable", "Cost per unit", "30"));

        yield return new GeneratorTool("commission-calculator", "Commission calculator", Category, a =>
        {
            double sales = a.Number("sales"), commission = sales * a.Number("rate") / 100 + a.Number("base");
            return Fmt.Report(("Commission", Fmt.Money(sales * a.Number("rate") / 100)), ("Total pay", Fmt.Money(commission)));
        }, Num("sales", "Sales", "25000"), Num("rate", "Commission (%)", "5", 0, 100), Num("base", "Base pay", "0"));

        yield return new GeneratorTool("revenue-calculator", "Revenue calculator", Category, a =>
        {
            double units = a.Number("units"), revenue = units * a.Number("price"), costs = units * a.Number("cost");
            return Fmt.Report(("Revenue", Fmt.Money(revenue)), ("Costs", Fmt.Money(costs)), ("Profit", Fmt.Money(revenue - costs)),
                ("Margin", revenue == 0 ? "0%" : Fmt.Pct((revenue - costs) / revenue * 100)));
        }, Num("units", "Units sold", "1000"), Num("price", "Price per unit", "25"), Num("cost", "Cost per unit", "10"));

        yield return new GeneratorTool("unit-price", "Unit price comparison", Category, a =>
        {
            double pa = a.Number("priceA"), qa = a.Number("quantityA"), pb = a.Number("priceB"), qb = a.Number("quantityB");
            if (qa <= 0) throw new ToolException("Quantity A must be more than 0.");
            var rows = new List<(string, string)> { ("A per unit", Fmt.N(pa / qa, 4)) };
            if (qb > 0)
            {
                rows.Add(("B per unit", Fmt.N(pb / qb, 4)));
                var (better, cheap, dear) = pa / qa <= pb / qb ? ("A", pa / qa, pb / qb) : ("B", pb / qb, pa / qa);
                rows.Add(("Better value", cheap == dear ? "same" : $"{better}, {Fmt.Pct((1 - cheap / dear) * 100)} cheaper per unit"));
            }
            return Fmt.Report([.. rows]);
        }, Num("priceA", "Price A", "3.49"), Num("quantityA", "Quantity A", "500"), Num("priceB", "Price B", "5.99"), Num("quantityB", "Quantity B", "1000"));

        yield return new GeneratorTool("electricity-cost-calculator", "Electricity cost", Category, a =>
        {
            var kwhDay = a.Number("watts") * a.Number("hours") / 1000 * Math.Max(1, a.Number("count"));
            var price = a.Number("price");
            return Fmt.Report(("Energy per day", Fmt.N(kwhDay, 3) + " kWh"), ("Cost per day", Fmt.Money(kwhDay * price)), ("Cost per month (30 days)", Fmt.Money(kwhDay * 30 * price)),
                ("Cost per year", Fmt.Money(kwhDay * 365 * price)));
        }, Num("watts", "Power (watts)", "100"), Num("hours", "Hours used per day", "5", 0, 24), Num("price", "Price per kWh", "0.25"), Num("count", "How many devices", "1", 1, 100000));

        yield return new GeneratorTool("fuel-cost-calculator", "Fuel cost", Category, a =>
        {
            double distance = a.Number("distance"), economy = a.Number("economy"), price = a.Number("price");
            if (economy <= 0) throw new ToolException("Fuel economy must be more than 0.");
            var fuel = a.Choice("unit") switch { "L/100km" => distance * economy / 100, "km/L" => distance / economy, _ => distance / economy };
            var unit = a.Choice("unit") == "mpg" ? "gallons" : "litres";
            return Fmt.Report(("Fuel needed", $"{Fmt.N(fuel, 2)} {unit}"), ("Cost", Fmt.Money(fuel * price)), ("Return trip", Fmt.Money(fuel * price * 2)));
        }, Num("distance", "Distance (km, or miles for mpg)", "300"), Num("economy", "Fuel economy", "7"),
           new ToolParam("unit", "Economy unit", ParamType.Choice, "L/100km", ["L/100km", "km/L", "mpg"]), Num("price", "Price per litre (or gallon)", "1.80"));

        // Marketing
        yield return new GeneratorTool("roi-calculator", "ROI calculator", Marketing, a =>
        {
            double invested = a.Number("invested"), returned = a.Number("returned");
            if (invested == 0) throw new ToolException("The amount invested can't be 0.");
            return Fmt.Report(("ROI", Fmt.Pct((returned - invested) / invested * 100)), ("Gain", Fmt.Money(returned - invested)));
        }, Num("invested", "Invested", "1000"), Num("returned", "Returned", "1500"));
        yield return Ratio("roas-calculator", "ROAS calculator", "revenue", "Revenue from ads", "5000", "spend", "Ad spend", "1000", (r, s) =>
            Fmt.Report(("ROAS", Fmt.N(r / s, 2) + "x"), ("As a percentage", Fmt.Pct(r / s * 100)), ("Profit after ad spend", Fmt.Money(r - s))));
        yield return Ratio("cpc-calculator", "Cost per click", "cost", "Total cost", "500", "clicks", "Clicks", "250", (c, k) => $"CPC: {Fmt.Money(c / k)}");
        yield return Ratio("cpm-calculator", "Cost per 1,000 views (CPM)", "cost", "Total cost", "500", "impressions", "Impressions", "100000", (c, i) => $"CPM: {Fmt.Money(c / i * 1000)}");
        yield return Ratio("ctr-calculator", "Click-through rate", "clicks", "Clicks", "250", "impressions", "Impressions", "10000", (c, i) => $"CTR: {Fmt.Pct(c / i * 100)}");
        yield return Ratio("conversion-rate", "Conversion rate", "conversions", "Conversions", "40", "visitors", "Visitors", "2000", (c, v) => $"Conversion rate: {Fmt.Pct(c / v * 100)}");

        // Health
        yield return new GeneratorTool("bmi-calculator", "BMI calculator", Health, a =>
        {
            double weight = a.Number("weight"), height = a.Number("height");
            var metric = a.Choice("units") == "metric";
            var kg = metric ? weight : weight * 0.45359237;
            var m = metric ? height / 100 : height * 0.0254;
            if (m <= 0 || kg <= 0) throw new ToolException("Type your weight and height.");
            var bmi = kg / (m * m);
            var label = bmi switch { < 18.5 => "underweight", < 25 => "healthy weight", < 30 => "overweight", _ => "obese" };
            var (lo, hi) = (18.5 * m * m, 24.9 * m * m);
            var range = metric ? $"{Fmt.N(lo, 1)} to {Fmt.N(hi, 1)} kg" : $"{Fmt.N(lo / 0.45359237, 1)} to {Fmt.N(hi / 0.45359237, 1)} lb";
            return Fmt.Report(("BMI", Fmt.N(bmi, 1)), ("Category (adult)", label), ("Healthy weight for your height", range));
        }, new ToolParam("units", "Units", ParamType.Choice, "metric", ["metric", "imperial"]),
           Num("weight", "Weight (kg or lb)", "70"), Num("height", "Height (cm or inches)", "175"));

        yield return new GeneratorTool("calorie-calculator", "Calorie calculator", Health, a =>
        {
            double kg = a.Number("weight"), cm = a.Number("height"), age = a.Number("age");
            var bmr = 10 * kg + 6.25 * cm - 5 * age + (a.Choice("sex") == "male" ? 5 : -161); // Mifflin-St Jeor
            var factor = a.Choice("activity") switch { "sedentary" => 1.2, "light" => 1.375, "moderate" => 1.55, "active" => 1.725, _ => 1.9 };
            var tdee = bmr * factor;
            return Fmt.Report(("Resting (BMR)", $"{Fmt.N(bmr, 0)} kcal"), ("To stay the same", $"{Fmt.N(tdee, 0)} kcal/day"),
                ("To lose about 0.5 kg a week", $"{Fmt.N(tdee - 500, 0)} kcal/day"), ("To gain about 0.5 kg a week", $"{Fmt.N(tdee + 500, 0)} kcal/day"));
        }, new ToolParam("sex", "Sex", ParamType.Choice, "male", ["male", "female"]), Num("age", "Age", "30", 15, 100),
           Num("weight", "Weight (kg)", "70", 20, 400), Num("height", "Height (cm)", "175", 100, 250),
           new ToolParam("activity", "Activity", ParamType.Choice, "moderate", ["sedentary", "light", "moderate", "active", "very active"]));

        yield return new GeneratorTool("pace-calculator", "Running pace", Health, a =>
        {
            var distance = a.Number("distance");
            var km = a.Choice("unit") == "km" ? distance : distance * 1.609344;
            var seconds = Clock(a.Text("time"));
            if (km <= 0 || seconds <= 0) throw new ToolException("Type a distance and a time.");
            var perKm = seconds / km;
            var rows = new List<(string, string)>
            {
                ("Pace per km", Hms(perKm)), ("Pace per mile", Hms(perKm * 1.609344)),
                ("Speed", $"{Fmt.N(km / (seconds / 3600), 2)} km/h ({Fmt.N(km / 1.609344 / (seconds / 3600), 2)} mph)"),
            };
            foreach (var (race, d) in new[] { ("5K", 5.0), ("10K", 10.0), ("Half marathon", 21.0975), ("Marathon", 42.195) })
                rows.Add(($"{race} at this pace", Hms(perKm * d)));
            return Fmt.Report([.. rows]);
        }, Num("distance", "Distance", "10"), new ToolParam("unit", "Unit", ParamType.Choice, "km", ["km", "miles"]),
           new ToolParam("time", "Time (h:mm:ss)", ParamType.Text, "0:55:00"));
    }

    private static GeneratorTool Ratio(string id, string name, string a1, string l1, string d1, string a2, string l2, string d2, Func<double, double, string> f) =>
        new(id, name, Marketing, a =>
        {
            var y = a.Number(a2);
            return y == 0 ? throw new ToolException($"{l2} can't be 0.") : f(a.Number(a1), y);
        }, Num(a1, l1, d1), Num(a2, l2, d2));

    /// <summary>"1:02:03", "45:10" or "90" (seconds).</summary>
    public static double Clock(string text)
    {
        double total = 0;
        foreach (var p in text.Trim().Split(':'))
        {
            if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v < 0) throw new ToolException($"\"{text}\" is not a time. Use h:mm:ss.");
            total = total * 60 + v;
        }
        return total;
    }

    public static string Hms(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Round(seconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:D2}:{t.Seconds:D2}" : $"{t.Minutes}:{t.Seconds:D2}";
    }
}
