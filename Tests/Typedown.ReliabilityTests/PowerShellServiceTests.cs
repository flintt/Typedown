using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Services;

namespace Typedown.ReliabilityTests
{
    /// <summary>Audit 2026-12-23 M6: an image upload script's file path never becomes PowerShell code.</summary>
    [TestClass]
    public class PowerShellServiceTests
    {
        private const string Hostile = "C:\\notes\\x\u2019;Write-Output INJECTED;#.png";

        [TestMethod]
        public void TheCallLineHoldsNoParameterText()
        {
            var line = PowerShellService.CallLine("Upload-Image", 2);
            Assert.AreEqual("Upload-Image $env:TYPEDOWN_SCRIPT_ARG0 $env:TYPEDOWN_SCRIPT_ARG1", line);
        }

        [TestMethod]
        public void AFileNameWithTypographicQuotesReachesTheScriptAsItIs()
        {
            // PowerShell takes ‘ ’ ‚ ‛ as single quotes: quoted into the script, this name ended the string and the rest ran.
            if (!OperatingSystem.IsWindows())
                Assert.Inconclusive("powershell.exe is on Windows only.");
            var lines = new PowerShellService().Invoke("function Upload-Image($path) { Write-Output (\"got:\" + $path) }", "Upload-Image", Hostile).ToList();
            CollectionAssert.AreEqual(new[] { "got:" + Hostile }, lines, string.Join(" | ", lines));
        }
    }
}
