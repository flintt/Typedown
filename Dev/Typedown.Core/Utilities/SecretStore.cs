using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// The app's secrets (a cloud storage connection's password or secret key, Phone reading's inbox token and key) in a
    /// file of its own, each sealed for the Windows user with DPAPI (CryptProtectData, the current user, an entropy of the
    /// app's own) - no longer in Windows' credential locker. The locker lives in lsass and on a PC where it stopped
    /// answering every call into it hung for good (2026-12-04, hp: "Application Hang ... lsass.exe:Vault"; Save in Settings
    /// > Cloud storage never came back, a test PowerShell's FindAllByResource neither). DPAPI works in the process (its keys
    /// are the user's own) and answered there throughout.
    ///
    /// The file: { "v": 1, "entries": { "&lt;resource&gt;": { "&lt;name&gt;": "&lt;base64 of the sealed UTF-8 text&gt;" } } } - the resource and
    /// name as the locker had them (an install's own resource, the connection's or inbox's id), so what was in the locker
    /// moves over as it was. Written beside and moved over; one change at a time across the app's copies (a named mutex).
    /// Nothing here logs or shows a secret. Kept free of WinRT and of the app's other types: the reliability tests compile
    /// it as it is, with a stand-in for DPAPI.
    /// </summary>
    public sealed partial class SecretStore
    {
        /// <summary>Seals and opens the bytes (DPAPI in the app; a stand-in in the tests).</summary>
        public interface IProtector
        {
            byte[] Protect(byte[] plain);
            byte[] Unprotect(byte[] sealedBytes);
        }

        /// <summary>A secret that is in the file but cannot be opened (sealed by another Windows user or PC, or damaged).</summary>
        public sealed class UnreadableException(string message, Exception inner = null) : Exception(message, inner);

        public string FilePath { get; }
        private readonly IProtector protector;
        private readonly object gate = new();
        private readonly string mutexName;

        public SecretStore(string filePath, IProtector protector = null)
        {
            FilePath = filePath;
            this.protector = protector ?? new Dpapi();
            mutexName = @"Local\secrets-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(filePath.ToLowerInvariant())))[..16];
        }

        /// <summary>The secret, or null when there is none. One that cannot be opened throws <see cref="UnreadableException"/>.</summary>
        public string Get(string resource, string name)
        {
            var sealedText = Str(Read()["entries"]?[resource]?[name]);
            if (sealedText == null) return null;
            try { return Encoding.UTF8.GetString(protector.Unprotect(Convert.FromBase64String(sealedText))); }
            catch (Exception ex) { throw new UnreadableException($"the secret {resource}/{name} cannot be opened", ex); }
        }

        /// <summary>Whether there is one (without opening it).</summary>
        public bool Has(string resource, string name) => Str(Read()["entries"]?[resource]?[name]) != null;

        /// <summary>The names under a resource.</summary>
        public IReadOnlyList<string> Names(string resource) =>
            (Read()["entries"]?[resource] as JsonObject)?.Select(p => p.Key).ToList() ?? new List<string>();

        /// <summary>Kept (replacing one of the same resource and name). Sealed first: a failure leaves the file as it was.</summary>
        public void Put(string resource, string name, string secret)
        {
            var sealedText = Convert.ToBase64String(protector.Protect(Encoding.UTF8.GetBytes(secret ?? "")));
            Change(o =>
            {
                if (o["entries"] is not JsonObject entries) o["entries"] = entries = new JsonObject();
                if (entries[resource] is not JsonObject r) entries[resource] = r = new JsonObject();
                r[name] = sealedText;
                return true;
            });
        }

        /// <summary>Gone; false when there was none.</summary>
        public bool Remove(string resource, string name) => Change(o =>
        {
            if (o["entries"]?[resource] is not JsonObject r || !r.Remove(name)) return false;
            if (r.Count == 0) ((JsonObject)o["entries"]).Remove(resource);
            return true;
        });

        private JsonObject Read()
        {
            try { return File.Exists(FilePath) ? JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject ?? new JsonObject() : new JsonObject(); }
            catch (System.Text.Json.JsonException) { return new JsonObject(); }
        }

        // Read, changed and written back with the lock held (this process's and the other copies'); written only when changed.
        private bool Change(Func<JsonObject, bool> change)
        {
            lock (gate)
            {
                using var mutex = new Mutex(false, mutexName);
                var owned = false;
                try
                {
                    try { owned = mutex.WaitOne(TimeSpan.FromSeconds(5)); }
                    catch (AbandonedMutexException) { owned = true; }
                    var o = Read();
                    if (!change(o)) return false;
                    o["v"] = 1;
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    // Through SafeFile: flushed to disk before it takes the file's place - moved over it unflushed, a power
                    // cut could leave it empty, read as no secrets, and the next change wrote only its own (the audit of
                    // 2026-12-23, P22).
                    SafeFile.WriteAllTextAtomic(FilePath, o.ToJsonString());
                    return true;
                }
                finally
                {
                    if (owned) mutex.ReleaseMutex();
                }
            }
        }

        private static string Str(JsonNode node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

        /// <summary>DPAPI for the current Windows user (CryptProtectData), never with a prompt, with the app's entropy.</summary>
        public sealed class Dpapi : IProtector
        {
            private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Typedown.SecretStore.v1");
            private const int UiForbidden = 0x1;

            public byte[] Protect(byte[] plain) => Run(plain, true);
            public byte[] Unprotect(byte[] sealedBytes) => Run(sealedBytes, false);

            private static byte[] Run(byte[] data, bool protect)
            {
                var input = Pin(data, out var inputHandle);
                var entropy = Pin(Entropy, out var entropyHandle);
                var output = default(Blob);
                try
                {
                    var ok = protect
                        ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output)
                        : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, ref output);
                    if (!ok) throw new CryptographicException(Marshal.GetLastWin32Error());
                    var result = new byte[output.Size];
                    Marshal.Copy(output.Data, result, 0, output.Size);
                    return result;
                }
                finally
                {
                    inputHandle.Free();
                    entropyHandle.Free();
                    if (output.Data != IntPtr.Zero) LocalFree(output.Data);
                }
            }

            private static Blob Pin(byte[] bytes, out GCHandle handle)
            {
                handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                return new Blob { Size = bytes.Length, Data = handle.AddrOfPinnedObject() };
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct Blob
            {
                public int Size;
                public IntPtr Data;
            }

            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            private static extern bool CryptProtectData(ref Blob dataIn, string description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob dataOut);

            [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
            private static extern bool CryptUnprotectData(ref Blob dataIn, IntPtr description, ref Blob entropy, IntPtr reserved, IntPtr prompt, int flags, ref Blob dataOut);

            [DllImport("kernel32.dll")]
            private static extern IntPtr LocalFree(IntPtr memory);
        }
    }
}
