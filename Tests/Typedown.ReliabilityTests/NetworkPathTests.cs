using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Utilities;

namespace Typedown.ReliabilityTests
{
    /// <summary>Audit 2026-12-23 H1: a document's pictures are not read from another computer's share.</summary>
    [TestClass]
    public class NetworkPathTests
    {
        [DataTestMethod]
        [DataRow(@"\\server\share\a.png", "server")]
        [DataRow("//server/share/a.png", "server")]
        [DataRow(@"\\attacker@SSL@443\s\a.png", "attacker@SSL@443")]
        [DataRow(@"\\?\UNC\server\share\a.png", "server")]
        [DataRow(@"\\server", "server")]
        [DataRow(@"\\\\server\share\a.png", "server")]
        [DataRow("///server/share/a.png", "server")]
        [DataRow(@"C:\notes\a.png", null)]
        [DataRow(@"\\?\C:\notes\a.png", null)]
        [DataRow(@"\\.\pipe\x", null)]
        [DataRow(@"\\", null)]
        [DataRow("", null)]
        [DataRow(null, null)]
        public void HostOf(string path, string host) => Assert.AreEqual(host, NetworkPath.HostOf(path));

        [DataTestMethod]
        [DataRow(@"C:\notes\a.png", null, true)]
        [DataRow(@"C:\notes\a.png", @"\\nas\docs\n.md", true)]
        [DataRow(@"\\nas\docs\a.png", @"\\NAS\other\n.md", true)]
        [DataRow(@"\\nas\docs\a.png", "//nas/docs/n.md", true)]
        [DataRow(@"\\attacker\s\a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\\attacker\s\a.png", null, false)]
        [DataRow(@"\\attacker\s\a.png", @"\\nas\docs\n.md", false)]
        [DataRow(@"\\attacker@SSL@443\s\a.png", @"\\attacker\docs\n.md", false)]
        [DataRow(@"\\?\UNC\attacker\s\a.png", @"C:\notes\n.md", false)]
        public void MayOpenFor(string path, string document, bool allowed) =>
            Assert.AreEqual(allowed, NetworkPath.MayOpenFor(path, document));

        /// <summary>
        /// Audit review 2026-12-23, 2.1 (4): a device path is no network path to HostOf, yet Windows hands
        /// \\.\GLOBALROOT\Device\Mup\host\... (and \??\UNC\host\...) to the network redirector all the same. Only
        /// \\?\X:\ - a drive's own path written long - is let through; the long UNC form is checked by its host.
        /// </summary>
        [DataTestMethod]
        [DataRow(@"\\.\GLOBALROOT\Device\Mup\attacker\s\a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\\?\GLOBALROOT\Device\Mup\attacker\s\a.png", @"\\attacker\docs\n.md", false)]
        [DataRow("//./GLOBALROOT/Device/Mup/attacker/s/a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\??\UNC\attacker\s\a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\??\C:\notes\a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\\.\UNC\attacker\s\a.png", @"C:\notes\n.md", false)]
        [DataRow(@"\\.\pipe\x", null, false)]
        [DataRow(@"\\.\C:\notes\a.png", null, false)]
        [DataRow(@"\\?\Volume{01234567-89ab-cdef-0123-456789abcdef}\a.png", null, false)]
        [DataRow(@"\\?\C:", null, false)]
        [DataRow(@"\\?\C:\notes\a.png", null, true)]
        [DataRow("//?/C:/notes/a.png", @"C:\notes\n.md", true)]
        [DataRow(@"\\?\UNC\nas\docs\a.png", @"\\nas\docs\n.md", true)]
        [DataRow(@"\\?\UNC\attacker\s\a.png", @"\\nas\docs\n.md", false)]
        public void DevicePaths(string path, string document, bool allowed) =>
            Assert.AreEqual(allowed, NetworkPath.MayOpenFor(path, document), path);
    }
}
