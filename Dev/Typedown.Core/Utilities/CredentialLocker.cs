using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Security.Credentials;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// Windows' credential locker (PasswordVault), only to take over what earlier versions kept there and to tidy it up:
    /// the secrets are kept in <see cref="SecretStore"/> now. Every call runs on a thread of its own and is waited for a
    /// few seconds at most: on a PC where the locker (in lsass) stopped answering, a call never came back (2026-12-04,
    /// hp). One call at a time - while one hangs, the next is not started (each would hold a thread for good) and says
    /// "no answer" at once.
    /// </summary>
    public static class CredentialLocker
    {
        /// <summary>The locker did not answer in time (or one call before still has not).</summary>
        public sealed class NoAnswerException(string message) : Exception(message);

        /// <summary>How long a call is waited for.</summary>
        public static TimeSpan Limit { get; set; } = TimeSpan.FromSeconds(5);

        // The locker's "element not found": no entry.
        private const int NotFound = unchecked((int)0x80070490);

        private static Task running = Task.CompletedTask;
        private static readonly object gate = new();

        /// <summary>The test host's: every call into the locker hangs until it is cleared, as on hp.</summary>
        public static volatile bool TestHang;

        private static async Task<T> Call<T>(string what, Func<T> call)
        {
            Task<T> task;
            lock (gate)
            {
                if (!running.IsCompleted) throw new NoAnswerException($"the credential locker has not answered an earlier call ({what} not tried)");
                task = Task.Factory.StartNew(() =>
                {
                    while (TestHang) Thread.Sleep(200);
                    return call();
                }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
                running = task;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (await Task.WhenAny(task, Task.Delay(Limit)).ConfigureAwait(false) != task)
            {
                Log.Debug($"credential locker: no answer to {what} in {Limit.TotalSeconds:0} s");
                // Its failure, if it ever comes, is not left unobserved.
                _ = task.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                throw new NoAnswerException($"the credential locker did not answer {what} in {Limit.TotalSeconds:0} s");
            }
            var result = await task.ConfigureAwait(false);
            Log.Debug($"credential locker: {what} in {clock.ElapsedMilliseconds} ms");
            return result;
        }

        /// <summary>The secret kept under the resource and name, or null when there is none.</summary>
        public static Task<string> ReadAsync(string resource, string name) => Call("a read", () =>
        {
            try
            {
                var c = new PasswordVault().Retrieve(resource, name);
                c.RetrievePassword();
                return c.Password;
            }
            catch (Exception ex) when (ex.HResult == NotFound) { return null; }
        });

        /// <summary>Every name and secret under the resource.</summary>
        public static Task<IReadOnlyList<(string Name, string Secret)>> ReadAllAsync(string resource) => Call("a list", () =>
        {
            try
            {
                return (IReadOnlyList<(string, string)>)new PasswordVault().FindAllByResource(resource).Select(c =>
                {
                    c.RetrievePassword();
                    return (c.UserName, c.Password);
                }).ToList();
            }
            catch (Exception ex) when (ex.HResult == NotFound) { return Array.Empty<(string, string)>(); }
        });

        /// <summary>The entry removed when the locker answers; nothing waits for it and a failure is only logged.</summary>
        public static void ForgetLater(string resource, string name) => _ = Task.Run(async () =>
        {
            try
            {
                await Call("a removal", () =>
                {
                    var vault = new PasswordVault();
                    try { vault.Remove(vault.Retrieve(resource, name)); }
                    catch (Exception ex) when (ex.HResult == NotFound) { }
                    return true;
                }).ConfigureAwait(false);
            }
            catch (Exception ex) { Log.Debug("credential locker: an old entry not removed: " + ex.Message); }
        });
    }
}
