using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

// ==========================
// Personal Finance & Debt Manager
// Single-file C# Console App
// ==========================

// --------------- Models & Base Transaction ---------------
public abstract class Transaction
{
    public string Person { get; set; }          // The other person (friend / family)
    public double Amount { get; set; }          // Positive amount
    public string Reason { get; set; }          // e.g., "chai", "printing", "biryani"
    public DateTime CreatedDate { get; set; }   // When record created
    public DateTime? DueDate { get; set; }      // Optional due date
    public bool IsPaid { get; set; }            // Paid or not

    public Transaction() { }

    public Transaction(string person, double amount, string reason, DateTime? due)
    {
        Person = person;
        Amount = amount;
        Reason = reason;
        CreatedDate = DateTime.Today;
        DueDate = due;
        IsPaid = false;
    }
}

// Debit: you OWE others
public class Debit : Transaction
{
    public Debit() { }
    public Debit(string person, double amount, string reason, DateTime? due) : base(person, amount, reason, due) { }
}

// Credit: others OWE you
public class Credit : Transaction
{
    public Credit() { }
    public Credit(string person, double amount, string reason, DateTime? due) : base(person, amount, reason, due) { }
}

// ---------------- Payment Plans (Polymorphism) ----------------
public abstract class PaymentPlan
{
    public abstract double GetMonthlyPayment(); // abstract method
}

public class LumpSumPlan : PaymentPlan
{
    public double Amount { get; set; }
    public LumpSumPlan(double amount) { Amount = amount; }
    public override double GetMonthlyPayment() => Amount;
}

public class EMIPlan : PaymentPlan
{
    // Simple EMI formula approximation: monthly = principal*(rate/1200) / (1 - (1+r/1200)^(-months))
    public double Principal { get; set; }
    public double AnnualRatePercent { get; set; } // e.g., 12 for 12% annually
    public int Months { get; set; }

    public EMIPlan(double principal, double annualRatePercent, int months)
    {
        Principal = principal;
        AnnualRatePercent = annualRatePercent;
        Months = months;
    }

    public override double GetMonthlyPayment()
    {
        if (Months <= 0) return Principal;
        double r = AnnualRatePercent / 1200.0; // monthly rate in decimals
        if (r == 0) return Principal / Months;
        double numerator = Principal * r;
        double denominator = 1 - Math.Pow(1 + r, -Months);
        return numerator / denominator;
    }
}

// ---------------- DebtRecord Builder ----------------
public class DebtRecord
{
    public Transaction Record { get; private set; }
    public PaymentPlan Plan { get; private set; } // optional (EMI or LumpSum)

    public DebtRecord(Transaction t, PaymentPlan p = null)
    {
        Record = t;
        Plan = p ?? new LumpSumPlan(t.Amount);
    }

    public override string ToString()
    {
        string type = Record is Debit ? "You OWE" : "Owes You";
        string due = Record.DueDate.HasValue ? Record.DueDate.Value.ToString("yyyy-MM-dd") : "No due date";
        string paid = Record.IsPaid ? "PAID" : "PENDING";
        return $"{type}: {Record.Person} - {Record.Amount:C0} - {Record.Reason} - Due: {due} - {paid}";
    }
}

public class DebtBuilder
{
    private string person;
    private double amount;
    private string reason;
    private DateTime? due;
    private bool isDebit = true; // default you owe

    public DebtBuilder SetPerson(string p) { person = p; return this; }
    public DebtBuilder SetAmount(double a) { amount = a; return this; }
    public DebtBuilder SetReason(string r) { reason = r; return this; }
    public DebtBuilder SetDueDate(DateTime? d) { due = d; return this; }
    public DebtBuilder SetIsDebit(bool val) { isDebit = val; return this; }

    public DebtRecord Build()
    {
        Transaction t = isDebit ? (Transaction)new Debit(person, amount, reason, due) : new Credit(person, amount, reason, due);
        return new DebtRecord(t);
    }
}

// ---------------- Repository (save/load) ----------------
public class DebtRepository
{
    private List<DebtRecord> records = new List<DebtRecord>();
    private const string DebtFile = "debts.json";

    public IReadOnlyList<DebtRecord> All => records.AsReadOnly();

    public void Add(DebtRecord d) => records.Add(d);

    public void Remove(DebtRecord d) => records.Remove(d);

    public void MarkPaid(DebtRecord d) => d.Record.IsPaid = true;

    public List<DebtRecord> GetPending() => records.Where(r => !r.Record.IsPaid).ToList();

    // Save / Load using JSON
    //public void Save()
    //{
    //    var simple = records.Select(r => new
    //    {
    //        Type = r.Record is Debit ? "Debit" : "Credit",
    //        Person = r.Record.Person,
    //        Amount = r.Record.Amount,
    //        Reason = r.Record.Reason,
    //        CreatedDate = r.Record.CreatedDate,
    //        DueDate = r.Record.DueDate,
    //        IsPaid = r.Record.IsPaid,
    //        Plan = r.Plan is EMIPlan emi
    //               ? new { Kind = "EMI", principal = emi.Principal, rate = emi.AnnualRatePercent, months = emi.Months, amount = r.Plan.GetMonthlyPayment() }
    //               : new { Kind = "Lump", principal = (double?)null, rate = (double?)null, months = (int?)null, amount = r.Plan.GetMonthlyPayment() }
    //    }).ToList();

    //    string json = JsonSerializer.Serialize(simple, new JsonSerializerOptions { WriteIndented = true });
    //    File.WriteAllText(DebtFile, json);
    //}


    public void Load()
    {
        records.Clear();
        if (!File.Exists(DebtFile)) return;

        try
        {
            string json = File.ReadAllText(DebtFile);
            var arr = JsonDocument.Parse(json).RootElement.EnumerateArray();
            foreach (var el in arr)
            {
                string type = el.GetProperty("Type").GetString();
                string person = el.GetProperty("Person").GetString();
                double amount = el.GetProperty("Amount").GetDouble();
                string reason = el.GetProperty("Reason").GetString();
                DateTime created = el.GetProperty("CreatedDate").GetDateTime();
                DateTime? due = null;
                if (el.TryGetProperty("DueDate", out var dueProp) && dueProp.ValueKind != JsonValueKind.Null)
                    due = dueProp.GetDateTime();
                bool isPaid = el.GetProperty("IsPaid").GetBoolean();

                Transaction t = type == "Debit" ? (Transaction)new Debit(person, amount, reason, due) : new Credit(person, amount, reason, due);
                t.CreatedDate = created;
                t.IsPaid = isPaid;

                PaymentPlan plan = null;
                var planEl = el.GetProperty("Plan");
                string kind = planEl.GetProperty("Kind").GetString();
                if (kind == "EMI")
                {
                    double principal = planEl.GetProperty("principal").GetDouble();
                    double rate = planEl.GetProperty("rate").GetDouble();
                    int months = planEl.GetProperty("months").GetInt32();
                    plan = new EMIPlan(principal, rate, months);
                }
                else
                {
                    double a = planEl.GetProperty("amount").GetDouble();
                    plan = new LumpSumPlan(a);
                }

                records.Add(new DebtRecord(t, plan));
            }
        }
        catch
        {
            // If load fails, start fresh but do not crash
            records.Clear();
        }
    }
}

// ---------------- Expense Tracking & Profile ----------------
public class Expense
{
    public DateTime Date { get; set; }
    public double Amount { get; set; }
    public string Item { get; set; }
}

public class ExpenseRepo
{
    private List<Expense> expenses = new List<Expense>();
    private const string ExpenseFile = "expenses.json";

    public void Add(Expense e) => expenses.Add(e);

    public List<Expense> GetAll() => expenses.ToList();

    public List<Expense> GetByDate(DateTime date) => expenses.Where(x => x.Date.Date == date.Date).ToList();

    public List<Expense> GetLastNDays(int n)
    {
        DateTime cutoff = DateTime.Today.AddDays(-n + 1);
        return expenses.Where(x => x.Date.Date >= cutoff.Date).ToList();
    }

    public double GetAverageDailyExpense(int days = 30)
    {
        DateTime from = DateTime.Today.AddDays(-days + 1);
        var last = expenses.Where(x => x.Date.Date >= from.Date).GroupBy(x => x.Date.Date)
            .Select(g => g.Sum(x => x.Amount)).ToList();
        if (last.Count == 0) return 0;
        return last.Average();
    }

    public void Save()
    {
        string json = JsonSerializer.Serialize(expenses, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ExpenseFile, json);
    }

    public void Load()
    {
        expenses.Clear();
        if (!File.Exists(ExpenseFile)) return;
        try
        {
            string json = File.ReadAllText(ExpenseFile);
            expenses = JsonSerializer.Deserialize<List<Expense>>(json) ?? new List<Expense>();
        }
        catch
        {
            expenses.Clear();
        }
    }
}

public class UserProfile
{
    public double MonthlyPocket { get; set; } = 0;
    public double CurrentBalance { get; set; } = 0;
    private const string ProfileFile = "profile.json";

    public void Save()
    {
        var json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ProfileFile, json);
    }

    public void Load()
    {
        if (!File.Exists(ProfileFile)) return;
        try
        {
            string json = File.ReadAllText(ProfileFile);
            var p = JsonSerializer.Deserialize<UserProfile>(json);
            if (p != null)
            {
                MonthlyPocket = p.MonthlyPocket;
                CurrentBalance = p.CurrentBalance;
            }
        }
        catch { }
    }
}

// -------------- Due-date Notifier (Observer) ----------------
public interface IObserver
{
    void Notify(DebtRecord d);
}

public class DueDateNotifier
{
    private List<IObserver> observers = new List<IObserver>();
    public void Subscribe(IObserver o) => observers.Add(o);
    public void Unsubscribe(IObserver o) => observers.Remove(o);

    // Check debts and notify observers if due today or tomorrow (or overdue)
    public void CheckAndNotify(IEnumerable<DebtRecord> records)
    {
        DateTime today = DateTime.Today;
        foreach (var d in records)
        {
            if (d.Record.DueDate.HasValue && !d.Record.IsPaid)
            {
                var days = (d.Record.DueDate.Value.Date - today).Days;
                if (days <= 1) // due today or tomorrow or overdue
                {
                    foreach (var obs in observers) obs.Notify(d);
                }
            }
        }
    }
}

public class ConsoleNotifier : IObserver
{
    public void Notify(DebtRecord d)
    {
        var days = (d.Record.DueDate.Value.Date - DateTime.Today).Days;
        string when = days < 0 ? $"Overdue by {Math.Abs(days)} day(s)" : days == 0 ? "Due Today" : "Due Tomorrow";
        Console.WriteLine($"[REMINDER] {when}: {d.Record.Person} - {d.Record.Amount:C0} - {d.Record.Reason}");
    }
}

// -------------- Utility & UI ----------------
static class Util
{
    public static double ReadDouble(string prompt, double min = double.NegativeInfinity, double max = double.PositiveInfinity)
    {
        while (true)
        {
            Console.Write(prompt);
            string s = Console.ReadLine();
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double v))
            {
                if (v >= min && v <= max) return v;
            }
            Console.WriteLine("Invalid number. Try again.");
        }
    }

    public static int ReadInt(string prompt, int min = int.MinValue, int max = int.MaxValue)
    {
        while (true)
        {
            Console.Write(prompt);
            string s = Console.ReadLine();
            if (int.TryParse(s, out int v))
            {
                if (v >= min && v <= max) return v;
            }
            Console.WriteLine("Invalid integer. Try again.");
        }
    }

    public static DateTime? ReadDateOptional(string prompt)
    {
        Console.Write(prompt + " (enter blank for none, format yyyy-mm-dd): ");
        string s = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(s)) return null;
        if (DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d))
            return d;
        Console.WriteLine("Invalid date format. Use yyyy-mm-dd.");
        return ReadDateOptional(prompt);
    }

    public static string ReadNonEmpty(string prompt)
    {
        while (true)
        {
            Console.Write(prompt);
            string s = Console.ReadLine();
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
            Console.WriteLine("Input cannot be empty.");
        }
    }
}

// -------------- Main Program ----------------
class Program
{
    static DebtRepository debtRepo = new DebtRepository();
    static ExpenseRepo expenseRepo = new ExpenseRepo();
    static UserProfile profile = new UserProfile();
    static DueDateNotifier notifier = new DueDateNotifier();
    static ConsoleNotifier consoleNotifier = new ConsoleNotifier();

    static void Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        // Load data
        debtRepo.Load();
        expenseRepo.Load();
        profile.Load();

        notifier.Subscribe(consoleNotifier);

        ShowWelcome();
        notifier.CheckAndNotify(debtRepo.GetPending());

        while (true)
        {
            ShowMainMenu();
            int choice = Util.ReadInt("Choose option: ", 0, 15);
            Console.WriteLine();
            switch (choice)
            {
                case 0: ExitAndSave(); return;
                case 1: AddDebtOrCredit(); break;
                case 2: ShowAllDebts(); break;
                case 3: MarkDebtPaid(); break;
                case 4: AddExpense(); break;
                case 5: ShowTodaySummary(); break;
                case 6: GroupSplit(); break;
                case 7: PredictRunOut(); break;
                case 8: SpendLimitWarning(); break;
                case 9: ConfigureProfile(); break;
                case 10: ManualDueCheck(); break;
                case 11: ShowExpenses(); break;
                case 12: AddEMIPlanForDebt(); break;
                case 13: SaveNow(); break;
                case 14: LoadNow(); break;
                case 15: ClearPaidRecords(); break;
                default: Console.WriteLine("Invalid option."); break;
            }
            Console.WriteLine("\nPress ENTER to continue...");
            Console.ReadLine();
        }
    }

    static void ShowWelcome()
    {
        Console.Clear();
        Console.WriteLine("==============================================");
        Console.WriteLine(" Personal Finance & Debt Manager - Karachi");
        Console.WriteLine("==============================================");
        Console.WriteLine("Friendly, console-based app for students to track debts, expenses and predictions.");
        Console.WriteLine();
        Console.WriteLine($"Profile: Monthly pocket = {profile.MonthlyPocket:C0}, Balance = {profile.CurrentBalance:C0}");
        Console.WriteLine();
    }

    static void ShowMainMenu()
    {
        Console.WriteLine("Main Menu:");
        Console.WriteLine("1. Add Debt / Credit");
        Console.WriteLine("2. Show all debts & credits");
        Console.WriteLine("3. Mark a debt/credit as PAID");
        Console.WriteLine("4. Add Expense (daily)");
        Console.WriteLine("5. Show Today's SMS-style Summary");
        Console.WriteLine("6. Group Expense Split (create debts for friends)");
        Console.WriteLine("7. Predict when you'll run out of money");
        Console.WriteLine("8. Check Spend Limit Warning (recent vs avg)");
        Console.WriteLine("9. Configure Profile (monthly pocket, balance)");
        Console.WriteLine("10. Manual Due-date Check (show reminders)");
        Console.WriteLine("11. Show Expense History");
        Console.WriteLine("12. Add EMI Plan to a debt");
        Console.WriteLine("13. Save Now");
        Console.WriteLine("14. Load Now");
        Console.WriteLine("15. Clear PAID records (archive)");
        Console.WriteLine("0. Exit");
    }

    // ---------- Feature Implementations ----------

    static void AddDebtOrCredit()
    {
        Console.WriteLine("Add a new record");
        bool owes = false;
        while (true)
        {
            Console.Write("Is this (1) You OWE someone or (2) Someone OWES you? Enter 1 or 2: ");
            string s = Console.ReadLine();
            if (s == "1") { owes = true; break; }
            if (s == "2") { owes = false; break; }
            Console.WriteLine("Invalid selection.");
        }
        string person = Util.ReadNonEmpty("Person name: ");
        double amount = Util.ReadDouble("Amount (numeric): ", 0.01);
        string reason = Util.ReadNonEmpty("Reason (chai/printing/biryani etc.): ");
        DateTime? due = Util.ReadDateOptional("Due date");
        var builder = new DebtBuilder().SetPerson(person).SetAmount(amount).SetReason(reason).SetDueDate(due).SetIsDebit(owes);
        var record = builder.Build();
        debtRepo.Add(record);
        Console.WriteLine("Saved: " + record.ToString());
    }

    static void ShowAllDebts()
    {
        var all = debtRepo.All;
        if (all.Count == 0) { Console.WriteLine("No debt/credit records."); return; }
        Console.WriteLine("All records:");
        int i = 1;
        foreach (var r in all)
        {
            Console.WriteLine($"{i++}. {r.ToString()}");
            // if EMI plan show monthly
            if (r.Plan is EMIPlan emi)
            {
                Console.WriteLine($"   EMI → Monthly: {emi.GetMonthlyPayment():C0} for {emi.Months} months (Rate {emi.AnnualRatePercent}% )");
            }
        }
    }

    static void MarkDebtPaid()
    {
        var pending = debtRepo.All;
        if (!pending.Any()) { Console.WriteLine("No records."); return; }
        ShowAllDebts();
        int idx = Util.ReadInt("Enter record number to mark as PAID: ", 1, pending.Count);
        var rec = pending[idx - 1];
        if (rec.Record.IsPaid) { Console.WriteLine("Already paid."); return; }
        rec.Record.IsPaid = true;
        // If it's a credit (others owe you), mark as received increases balance
        if (rec.Record is Credit)
        {
            profile.CurrentBalance += rec.Record.Amount;
            Console.WriteLine($"Balance updated: +{rec.Record.Amount:C0}. New balance: {profile.CurrentBalance:C0}");
        }
        else // if you paid someone, reduce balance
        {
            profile.CurrentBalance -= rec.Record.Amount;
            Console.WriteLine($"Balance updated: -{rec.Record.Amount:C0}. New balance: {profile.CurrentBalance:C0}");
        }
    }

    static void AddExpense()
    {
        Console.WriteLine("Add expense record (for daily spending)");
        string item = Util.ReadNonEmpty("Item (chai/food/transport): ");
        double amount = Util.ReadDouble("Amount: ", 0.01);
        var e = new Expense { Date = DateTime.Today, Amount = amount, Item = item };
        expenseRepo.Add(e);
        // reduce balance
        profile.CurrentBalance -= amount;
        Console.WriteLine($"Expense added: {e.Item} - {e.Amount:C0}. New balance: {profile.CurrentBalance:C0}");
    }

    static void ShowTodaySummary()
    {
        Console.WriteLine("Today's SMS-style summary:");
        var todayExpenses = expenseRepo.GetByDate(DateTime.Today);
        double spent = todayExpenses.Sum(x => x.Amount);
        var pending = debtRepo.GetPending();
        double totalPending = pending.Sum(x => x.Record.Amount);
        Console.WriteLine($"Today you spent: {spent:C0}");
        Console.WriteLine($"Number of items today: {todayExpenses.Count}");
        Console.WriteLine($"Total debts/credits pending: {totalPending:C0} (records: {pending.Count})");
        Console.WriteLine($"Current balance: {profile.CurrentBalance:C0}");
        Console.WriteLine("Quick breakdown (today):");
        foreach (var ex in todayExpenses)
            Console.WriteLine($" - {ex.Item} : {ex.Amount:C0}");
    }

    static void GroupSplit()
    {
        Console.WriteLine("Group Split -> create debts for friends");
        double total = Util.ReadDouble("Total bill amount: ", 0.01);
        int count = Util.ReadInt("Number of people involved (including you): ", 1);
        double myShare = Util.ReadDouble("Your actual contribution (what you paid now): ", 0.0, total);
        // compute per-person share
        double per = Math.Round(total / count, 0);
        Console.WriteLine($"Calculated share per person: {per:C0}");
        // ask for friend names who owe you (or you owe)
        Console.Write("Enter names of others who owe you (comma separated) OR leave blank if none: ");
        string line = Console.ReadLine();
        List<string> friends = new List<string>();
        if (!string.IsNullOrWhiteSpace(line))
        {
            friends = line.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
        }
        // If you paid more than your share, create credits (others owe you).
        double othersShareTotal = per * (count - 1);
        double shouldHavePaid = per;
        double difference = myShare - shouldHavePaid; // if positive, others owe you
        // For simplicity: create records for each friend provided; else ask for automatic creation
        if (friends.Count > 0)
        {
            foreach (var f in friends)
            {
                double owe = per;
                // if friend already paid some amount? we assume they owe full per
                var builder = new DebtBuilder().SetPerson(f).SetAmount(owe).SetReason("Group split").SetDueDate(null).SetIsDebit(false);
                var record = builder.Build();
                debtRepo.Add(record);
                Console.WriteLine($"Created credit: {f} owes you {owe:C0}");
            }
        }
        else
        {
            // Offer to create automatic records for (count-1) generic friends
            if (count - 1 > 0)
            {
                Console.Write($"No friend names given. Create {count - 1} generic debt records? (y/n): ");
                string s = Console.ReadLine();
                if (s.Trim().ToLower() == "y")
                {
                    for (int i = 1; i <= count - 1; i++)
                    {
                        string fn = $"Friend#{i}";
                        var builder = new DebtBuilder().SetPerson(fn).SetAmount(per).SetReason("Group split").SetDueDate(null).SetIsDebit(false);
                        debtRepo.Add(builder.Build());
                        Console.WriteLine($"Created credit: {fn} owes you {per:C0}");
                    }
                }
            }
        }
        // Adjust your balance: you paid 'myShare' now, others owe you later (if you paid more)
        profile.CurrentBalance -= myShare;
        Console.WriteLine($"Your balance reduced by {myShare:C0}. New balance: {profile.CurrentBalance:C0}");
    }

    static void PredictRunOut()
    {
        Console.WriteLine("Prediction: When you'll run out of money");
        Console.WriteLine($"Current balance: {profile.CurrentBalance:C0}");
        if (profile.MonthlyPocket <= 0)
        {
            Console.WriteLine("Monthly pocket money not set. Please set it via Configure Profile.");
            return;
        }
        double avgDaily = expenseRepo.GetAverageDailyExpense(30);
        if (avgDaily <= 0)
        {
            Console.WriteLine("Not enough expense history to predict. Add some expenses first.");
            return;
        }
        double days = profile.CurrentBalance / avgDaily;
        Console.WriteLine($"Based on average daily spend {avgDaily:C0}, you will run out in approx {Math.Floor(days)} day(s).");
        // also include pending debts: if many debts expected to be paid by you soon, include them
        double pendingYouOwe = debtRepo.GetPending().Where(r => r.Record is Debit).Sum(r => r.Record.Amount);
        if (pendingYouOwe > 0)
            Console.WriteLine($"Note: Pending debts you owe total {pendingYouOwe:C0} (not yet deducted in balance).");
    }

    static void SpendLimitWarning()
    {
        Console.WriteLine("Spend Limit Warning Check");
        // compute average daily over 30 days
        double avg30 = expenseRepo.GetAverageDailyExpense(30);
        // compute average over last 5 days
        var last5 = expenseRepo.GetLastNDays(5).GroupBy(x => x.Date.Date).Select(g => g.Sum(x => x.Amount)).ToList();
        double avg5 = last5.Count > 0 ? last5.Average() : 0;
        Console.WriteLine($"Avg daily (30d): {avg30:C0}, Avg daily (last 5d): {avg5:C0}");
        if (avg5 > avg30 * 1.2 && avg30 > 0) // last 5 days > 20% of 30d avg
        {
            Console.WriteLine("Warning: Your recent spending is higher than your normal average. Consider reducing expenses.");
        }
        else
        {
            Console.WriteLine("Spending is within normal limits.");
        }
    }

    static void ConfigureProfile()
    {
        Console.WriteLine("Profile Configuration");
        profile.MonthlyPocket = Util.ReadDouble("Monthly pocket money (enter 0 if none): ", 0);
        profile.CurrentBalance = Util.ReadDouble("Current available balance: ");
        profile.Save();
        Console.WriteLine("Profile saved.");
    }

    static void ManualDueCheck()
    {
        Console.WriteLine("Manual due-date check (today/tomorrow/overdue):");
        notifier.CheckAndNotify(debtRepo.GetPending());
    }

    static void ShowExpenses()
    {
        var all = expenseRepo.GetAll();
        if (!all.Any()) { Console.WriteLine("No expenses recorded."); return; }
        Console.WriteLine("Expense history (most recent first):");
        foreach (var e in all.OrderByDescending(x => x.Date))
            Console.WriteLine($"{e.Date:yyyy-MM-dd} - {e.Item} - {e.Amount:C0}");
    }

    static void AddEMIPlanForDebt()
    {
        Console.WriteLine("Add EMI plan to an existing debt (for larger debts).");
        var pending = debtRepo.All.Where(r => !r.Record.IsPaid).ToList();
        if (!pending.Any()) { Console.WriteLine("No pending debts."); return; }
        ShowAllDebts();
        int idx = Util.ReadInt("Choose record number to attach EMI plan: ", 1, pending.Count);
        var rec = pending[idx - 1];
        Console.WriteLine($"Selected: {rec.ToString()}");
        double principal = Util.ReadDouble($"Principal (default {rec.Record.Amount}): ", 0.01);
        double rate = Util.ReadDouble("Annual interest rate % (e.g., 12): ", 0);
        int months = Util.ReadInt("Months to repay: ", 1);
        var emi = new EMIPlan(principal, rate, months);
        // replace plan
        // create new DebtRecord with same transaction
        var newRec = new DebtRecord(rec.Record, emi);
        // replace in repository
        debtRepo.Remove(rec);
        debtRepo.Add(newRec);
        Console.WriteLine($"EMI plan added. Monthly payment: {emi.GetMonthlyPayment():C0} for {months} months.");
    }

    static void SaveNow()
    {
        //debtRepo.Save();
        expenseRepo.Save();
        profile.Save();
        Console.WriteLine("All data saved to disk.");
    }

    static void LoadNow()
    {
        debtRepo.Load();
        expenseRepo.Load();
        profile.Load();
        Console.WriteLine("Data loaded from disk.");
    }

    static void ClearPaidRecords()
    {
        Console.Write("This will remove PAID records permanently from active list. Proceed? (y/n): ");
        string s = Console.ReadLine();
        if (s.Trim().ToLower() != "y") { Console.WriteLine("Aborted."); return; }
        var paid = debtRepo.All.Where(r => r.Record.IsPaid).ToList();
        foreach (var p in paid) debtRepo.Remove(p);
        Console.WriteLine($"Removed {paid.Count} paid records.");
    }

    static void ExitAndSave()
    {
        SaveNow();
        Console.WriteLine("Goodbye — data saved. Stay safe!");
    }
}
