// Installs a staged All The Commands package into a LocalExile root using LECE's WaypointModInstaller
// (the same code path Waypoint uses): server half -> Mods/Binaries/<id>/, client half -> Client/Mods/<id>/.
//
// Usage: atc-install <packageDir> <localExileRoot> [--audit-only]

using LocalExile.Client.Waypoint;

if (args.Length < 2)
{
    Console.Error.WriteLine("Usage: atc-install <packageDir> <localExileRoot> [--audit-only]");
    return 2;
}

string packageDir = Path.GetFullPath(args[0]);
string root = Path.GetFullPath(args[1]);
bool auditOnly = args.Contains("--audit-only");

var installer = new WaypointModInstaller();
var options = new InstallOptions { EnableOnInstall = true, AllowRawAccess = true };

InstallAuditReport report = auditOnly
    ? installer.AuditPackage(packageDir, root, options)
    : installer.Install(packageDir, root, options);

Console.WriteLine(report.ToHumanReadableSummary());
return report.Succeeded ? 0 : 1;
