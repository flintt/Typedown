using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Typedown.Automation
{
    /// <summary>
    /// The current Windows user's SID string, which names the automation pipe. Asked of the process token directly:
    /// WindowsIdentity is not in netstandard2.0 or .NET Core 3.1 without another package, and typedownctl ships on the
    /// .NET Core 3.1 runtime the app carries (the app's SecurePipeListener does the same).
    /// </summary>
    public static class WindowsUser
    {
        public static string CurrentSid() => TokenSid(1 /* TokenUser */);

        /// <summary>
        /// The SID the process token gives as owner to what it creates: the user's own, but BUILTIN\Administrators (S-1-5-32-544)
        /// for an elevated administrator's token, such as an OpenSSH session's.
        /// </summary>
        public static string CurrentOwnerSid() => TokenSid(4 /* TokenOwner */);

        /// <summary>The owner SID of a kernel object (a pipe's other end, say), read through a handle opened with READ_CONTROL.</summary>
        public static string ObjectOwnerSid(SafeHandle handle)
        {
            var error = GetSecurityInfo(handle, 6 /* SE_KERNEL_OBJECT */, 1 /* OWNER_SECURITY_INFORMATION */, out var owner, out _, out _, out _, out var descriptor);
            if (error != 0) throw new Win32Exception((int)error);
            try { return SidString(owner); }
            finally { LocalFree(descriptor); }
        }

        // TOKEN_USER and TOKEN_OWNER both start with the SID's pointer.
        private static string TokenSid(int infoClass)
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x0008 /* TOKEN_QUERY */, out var token))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try
            {
                GetTokenInformation(token, infoClass, IntPtr.Zero, 0, out var length);
                var buffer = Marshal.AllocHGlobal(length);
                try
                {
                    if (!GetTokenInformation(token, infoClass, buffer, length, out _))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    return SidString(Marshal.ReadIntPtr(buffer));
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            finally
            {
                CloseHandle(token);
            }
        }

        private static string SidString(IntPtr sid)
        {
            if (!ConvertSidToStringSidW(sid, out var text))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            try { return Marshal.PtrToStringUni(text) ?? ""; }
            finally { LocalFree(text); }
        }

        [DllImport("advapi32.dll")]
        private static extern uint GetSecurityInfo(SafeHandle handle, int objectType, uint securityInfo, out IntPtr owner, out IntPtr group, out IntPtr dacl, out IntPtr sacl, out IntPtr securityDescriptor);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int length, out int returnLength);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr stringSid);

        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);
    }
}
