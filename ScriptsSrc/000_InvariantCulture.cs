// Fix (30/11/2026): some scripts (e.g. Properties Expanded) parse numbers like "-253.134" with the
// current culture; on a French Windows the decimal separator is ",", so they crash at startup.
// This sets the invariant culture for the script thread and as default before the other scripts start.
using System.Globalization;
using System.Threading;
using GTA;

public class InvariantCultureFix : Script
{
    public InvariantCultureFix()
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;
    }
}
