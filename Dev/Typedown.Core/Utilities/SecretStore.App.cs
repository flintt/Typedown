using System.IO;

namespace Typedown.Core.Utilities
{
    public sealed partial class SecretStore
    {
        private static SecretStore defaultStore;

        /// <summary>The app's, beside its other files, one per kind of install: an MSIX and the installer's exe of the same
        /// edition can share %LOCALAPPDATA%\&lt;name&gt; (on hp the exe's folder was there first and the MSIX wrote into it),
        /// and the exe's uninstaller removes its own file only (secrets-exe.json). The test host's under its own root.</summary>
        public static SecretStore Default => defaultStore ??= new SecretStore(Path.Combine(Config.LocalAppDataFolder,
            "secrets-" + (Config.IsAutomationTestHost ? "test" : Config.IsPackaged ? "msix" : "exe") + ".json"));
    }
}
