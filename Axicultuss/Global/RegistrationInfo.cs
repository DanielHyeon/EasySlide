namespace Axicultus;

/// <summary>
/// This installation's id and registered user, and how song licence lines show (Gf.Registration).
/// Kept in the settings' "config" section (ID, RegistrationUser, licNoSym, licEnforceDisplay).
/// </summary>
internal sealed class RegistrationInfo
{
	// 12 characters, made once per installation; a list file written here carries it.
	public string SystemId = "";
	// The name shown in the main window's title (About window).
	public string User = "";
	// Put between a licence administrator's name and number in a licence line ("CCLI#123").
	public string LicenceNumberSymbol = "#";
	// A song's licence line is shown on its first showing.
	public bool EnforceLicenceDisplay = true;
}
