using System.Globalization;
using HRManagement.TestSupport.Imports;

// PLAN-82 (P-15): the files of an agency that does not exist, filled into the templates the system issued. Called by
// scripts/ops082-make-synthetic-agency.ps1; the acceptance class uses the same SyntheticAgency.
if (args.Length != 6)
{
    Console.Error.WriteLine("usage: SyntheticAgency <templates folder> <output folder> <employees> <units> <under unit code or -> <faults: true|false>");
    return 2;
}

var templates = new SyntheticTemplates(Template("agency"), Template("pay"), Template("balances"), Template("bank"));
var today = DateOnly.FromDateTime(DateTime.Today);
var agency = HRManagement.TestSupport.Imports.SyntheticAgency.Create(templates, new SyntheticOptions
{
    Employees = int.Parse(args[2], CultureInfo.InvariantCulture),
    Units = int.Parse(args[3], CultureInfo.InvariantCulture),
    Under = args[4] == "-" ? null : args[4],
    WithFaults = bool.Parse(args[5]),
    Today = today
});

Directory.CreateDirectory(args[1]);
var units = agency.AgencyFile();
var pay = agency.PayFile();
Write("1-units-and-employees", units.Content);
Write("2-pay-and-accounts", pay.Content);
if (agency.CorrectedInSecondPayFile.Count > 0)
    Write("2b-pay-corrected", agency.CorrectedPayFile());
Write("3-opening-balances", agency.BalancesFile(today.Year));
Write("4-bank-confirmation", agency.BankFile(agency.Employees.Where(e => e.Account is not null).Select(e => new SyntheticBankLine(e.Account!, e.FullName, true))));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{agency.Units.Count} units under {agency.Under}, {agency.Employees.Count} employees, {agency.Employees.Count(e => e.Login)} marked for a login."));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"wrong on purpose: {units.Faults.Count + pay.Faults.Count} reasons."));
foreach (var fault in units.Faults.Concat(pay.Faults))
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {fault.Part}, row {fault.Row}, {fault.Column}: {fault.Reason}"));
return 0;

byte[] Template(string name) => File.ReadAllBytes(Path.Combine(args[0], name + ".xlsx"));

void Write(string name, byte[] content) => File.WriteAllBytes(Path.Combine(args[1], name + ".xlsx"), content);
