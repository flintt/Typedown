using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core.Utilities;
using Typedown.MobileProtocol;

namespace Typedown.Mobile
{
    /// <summary>
    /// The relay inbox a start over leaves behind (the journeys' B4, 2026-12-06): its phones were never told and went on
    /// pulling it, and paired again they listed the PC twice. Its phones are removed from it now (as Remove does: the
    /// relay answers them 401 from then on, and they say the PC removed them - paired again, the new inbox takes the old
    /// one's place, the phone app 0.9.20). Best effort: what could not be done is kept (its token, apart from the inbox's
    /// own secrets) and tried again when the dialog opens and at a send, for 7 days. The relay deletes the inbox itself
    /// once nobody uses it (the PC cannot leave as its last device).
    /// </summary>
    internal static partial class PhoneReading
    {
        private static readonly string RetiredResource = VaultResource + "-retired";
        private static readonly TimeSpan RetireFor = TimeSpan.FromDays(7), RetireLimit = TimeSpan.FromSeconds(20);
        private static int retiring;

        /// <summary>The relay inbox in use now, before a start over replaces it (with the inbox lock held): null on own
        /// storage, or when it cannot be read (nothing to retire then).</summary>
        private static (string Url, string Id, string Token)? RelayInboxBefore()
        {
            try
            {
                var state = ReadStateQuietly();
                if (Str(state?["inbox"]) is not { } id || Str(state["t"]) is "webdav" or "s3") return null;
                var s = ReadSecrets(id);
                if (s == null || s.Own != null || string.IsNullOrEmpty(s.Token)) return null;
                return (Str(state["url"]) ?? RelayUri.ToString(), id, s.Token);
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "the inbox before the start over: " + ex.Message); return null; }
        }

        /// <summary>Noted first (so a failure is tried again), then its phones removed; the note goes once that is done.</summary>
        private static async Task RetireAsync((string Url, string Id, string Token) old)
        {
            try
            {
                SecretStore.Default.Put(RetiredResource, old.Id, new JsonObject
                {
                    ["url"] = old.Url, ["token"] = old.Token, ["since"] = PackageWriter.Time(DateTimeOffset.UtcNow),
                }.ToJsonString());
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "noting the old inbox: " + ex.Message); }
            await RetireOnceAsync(old.Url, old.Id, old.Token);
        }

        /// <summary>Every phone of the old inbox removed; true when none is left there (or the inbox is gone).</summary>
        private static async Task<bool> RetireOnceAsync(string url, string id, string token)
        {
            using var limit = new CancellationTokenSource(RetireLimit);
            try
            {
                var relay = new RelayClient(http, new Uri(url));
                var phones = (await relay.Look(id, token, limit.Token)).Devices.Where(d => d.Kind == "phone").Select(d => d.Device).ToList();
                foreach (var phone in phones) await relay.Revoke(id, token, phone, limit.Token);
                Log.Debug($"phone reading: the inbox before the start over ({id}): {phones.Count} phone(s) removed from it");
                ForgetRetired(id);
                return true;
            }
            catch (RelayException ex) when ((int)ex.Status is 401 or 404 or 410)
            {
                // Gone already (deleted, or this PC's own access with it): nothing more to do there.
                Log.Debug($"phone reading: the inbox before the start over ({id}) is gone ({(int)ex.Status})");
                ForgetRetired(id);
                return true;
            }
            catch (Exception ex)
            {
                Log.WriteLocal("PhoneReading", $"the inbox before the start over ({id}): its phones not removed yet: " + ex.Message);
                return false;
            }
        }

        private static void ForgetRetired(string id)
        {
            try { SecretStore.Default.Remove(RetiredResource, id); }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "forgetting the old inbox: " + ex.Message); }
        }

        /// <summary>The old inboxes not done yet, tried again (the dialog opened, a send): on the thread pool, one round at
        /// a time; one noted more than 7 days ago is given up (its phones found out by then, or never will).</summary>
        internal static void RetryRetiredLater() => _ = Task.Run(async () =>
        {
            if (Interlocked.CompareExchange(ref retiring, 1, 0) != 0) return;
            try
            {
                foreach (var id in SecretStore.Default.Names(RetiredResource).ToList())
                {
                    var o = JsonNode.Parse(SecretStore.Default.Get(RetiredResource, id) ?? "{}") as JsonObject;
                    if (Str(o?["url"]) is not { } url || Str(o["token"]) is not { } token
                        || !DateTimeOffset.TryParse(Str(o["since"]), out var since) || DateTimeOffset.UtcNow - since > RetireFor)
                    {
                        Log.Debug($"phone reading: the inbox before the start over ({id}) given up");
                        ForgetRetired(id);
                        continue;
                    }
                    await RetireOnceAsync(url, id, token);
                }
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "the inboxes before a start over: " + ex.Message); }
            finally { Volatile.Write(ref retiring, 0); }
        });
    }
}
