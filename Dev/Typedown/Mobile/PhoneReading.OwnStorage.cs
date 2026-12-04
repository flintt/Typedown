using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core;
using Typedown.Core.Controls;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;
using Typedown.Storage;
using Windows.Security.Credentials;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// Send to phone through the user's own WebDAV or S3 (protocol §6-§8.3; free in every edition, the user 2026-12-03):
    /// the inbox is a folder of their storage, its connection one of StorageConnectionStore's (shared with remote
    /// documents later), its key and the phones' credentials in the credential locker as the relay's secrets are. The
    /// relay stays the default; Phone reading's Change… (or the first use's "Use my own storage…") switches.
    /// </summary>
    internal static partial class PhoneReading
    {
        private static readonly HttpClient storageHttp = new() { Timeout = TimeSpan.FromSeconds(60) };

        /// <param name="Phone">Other credentials for the phones (recommended), or null: the PC's own go in the QR code.</param>
        private sealed record OwnInbox(StorageInbox Store, string ConnectionId, StorageConnection Connection, (string User, string Secret)? Phone);

        // The phones' names from their sealed records (own storage only: the relay keeps none), for the device list.
        private static readonly ConcurrentDictionary<string, string> phoneNames = new();
        // This PC's pairing slots under way: the clean-up after a send leaves them alone.
        private static readonly ConcurrentDictionary<string, byte> activeSlots = new();

        private const int MinPassphrase = 6;

        /// <summary>Whether the inbox this install has is on own storage (the state file says so).</summary>
        private static bool OwnStorageState() =>
            WithStateLock(() => ReadState() is { } state && Str(state["t"]) is "webdav" or "s3");

        private static string OwnStorageDescription()
        {
            var id = WithStateLock(() => Str(ReadState()?["connection"]));
            return id == null ? "" : StorageConnectionStore.All().FirstOrDefault(e => e.Id == id)?.Connection.Describe() ?? "";
        }

        /// <summary>The inbox on own storage the state and the locker name (with the inbox lock held).</summary>
        private static Inbox LoadOwnInbox(JsonObject state, string id, Secrets s)
        {
            var connectionId = Str(s.Own["connection"]) ?? Str(state["connection"]) ?? throw new InboxLostException("no storage connection named");
            StorageConnectionStore.Entry entry;
            try { entry = StorageConnectionStore.Get(connectionId); }
            catch (Exception ex) { throw new InboxLostException("the credential locker failed: " + ex.Message, ex); }
            if (entry == null) throw new InboxLostException($"the storage connection {connectionId} is gone");
            var client = StorageClient.Create(storageHttp, entry.Connection);
            var keyId = s.KeyId ?? Str(state["kid"]) ?? throw new InboxLostException($"no key id for inbox {id}");
            return new Inbox(entry.Connection.Describe(), id, Str(s.Own["pc"]) ?? Str(state["pc"]), keyId, "", s.Key,
                new OwnInbox(new StorageInbox(client, id), entry.Id, entry.Connection, PhoneCredentials(s.Own)));
        }

        private static (string, string)? PhoneCredentials(JsonObject own) =>
            Str(own?["phoneUser"]) is { Length: > 0 } user ? (user, Str(own["phoneSecret"]) ?? "") : null;

        /// <summary>
        /// A new inbox in the connection's folder (with the inbox lock held): whatever was there removed (the caller has
        /// asked when another inbox was), tlm-inbox.json and this PC's record written, the key in the locker.
        /// </summary>
        private static async Task<Inbox> OpenOwnInboxAsync(string connectionId, StorageConnection connection, (string User, string Secret)? phone)
        {
            var client = StorageClient.Create(storageHttp, connection);
            var inbox = Ids.ToText(Ids.New());
            var pc = Ids.ToText(Ids.New());
            var keyId = Ids.ToText(Ids.New());
            var key = RandomNumberGenerator.GetBytes(32);
            var now = DateTimeOffset.UtcNow;
            var store = await StorageInbox.Create(client, inbox, now);
            await store.WriteDevice(pc, "pc", PcName, keyId, key, now);
            var t = connection.Kind == StorageKind.WebDav ? "webdav" : "s3";
            var own = new JsonObject { ["t"] = t, ["connection"] = connectionId, ["pc"] = pc };
            if (phone is { } p) { own["phoneUser"] = p.User; own["phoneSecret"] = p.Secret; }
            WriteSecrets(inbox, new Secrets("", key, keyId, null, own));
            try
            {
                var vault = new PasswordVault();
                foreach (var old in AllSecrets().Where(c => c.UserName != inbox).ToList()) vault.Remove(old);
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "removing old inboxes from the credential locker: " + ex.Message); }
            var state = new JsonObject { ["v"] = 1, ["t"] = t, ["connection"] = connectionId, ["inbox"] = inbox, ["pc"] = pc, ["kid"] = keyId, ["docs"] = new JsonObject() };
            WithStateLock(() => { WriteState(state); return true; });
            Log.Debug($"phone reading: inbox {inbox} opened on own storage ({t})");
            return new Inbox(connection.Describe(), inbox, pc, keyId, "", key, new OwnInbox(store, connectionId, connection, phone));
        }

        /// <summary>Start over on own storage (with the lock held): a new inbox in the same folder; false on the relay.</summary>
        private static async Task<bool> StartOverOwnAsync()
        {
            var state = WithStateLock(ReadState);
            if (Str(state?["t"]) is not ("webdav" or "s3")) return false;
            var s = Str(state["inbox"]) is { } id ? ReadSecrets(id) : null;
            var connectionId = Str(s?.Own?["connection"]) ?? Str(state["connection"]);
            var entry = connectionId == null ? null : StorageConnectionStore.Get(connectionId);
            if (entry == null) throw new InboxLostException("the storage connection is gone");
            await OpenOwnInboxAsync(entry.Id, entry.Connection, PhoneCredentials(s?.Own));
            return true;
        }

        /// <summary>The devices of the inbox as the relay lists them: on own storage from their sealed records (their names kept).</summary>
        private static async Task<IReadOnlyList<RelayDevice>> DevicesOf(Inbox inbox, CancellationToken ct = default)
        {
            if (inbox.Own == null) return await new RelayClient(http, new Uri(inbox.Url)).Devices(inbox.Id, inbox.Token, ct);
            var kid = Ids.FromText(inbox.KeyId);
            var devices = await inbox.Own.Store.Devices(id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null, ct);
            foreach (var d in devices) phoneNames[d.Device] = d.Name;
            return devices.Select(d => new RelayDevice(d.Device, d.Kind, d.Added, d.Added, false)).ToList();
        }

        private static string PhoneName(string device) =>
            phoneNames.TryGetValue(device, out var name) && name.Length > 0 ? name : device[..Math.Min(6, device.Length)];

        /// <summary>A phone removed on own storage: its record and acks deleted, nothing waits for it. The key stays: it
        /// keeps the credentials and would read a key update (protocol §6.3); the panel says how to cut it off.</summary>
        private static async Task<Inbox> RemoveOwnPhoneAsync(Inbox inbox, string device)
        {
            await inbox.Own.Store.RemoveDevice(device);
            try { UpdateState(inbox.Id, state => { if (state["phones"] is JsonArray known) state["phones"] = new JsonArray(known.Select(Str).Where(d => d != null && d != device).Select(d => (JsonNode)d).ToArray()); }); }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "known phones: " + ex.Message); }
            Log.Debug($"phone reading: phone {device} removed from the own-storage inbox");
            return inbox;
        }

        private static JsonObject OwnPayload(Inbox inbox) =>
            OwnStorageQr.Payload(inbox.Own.Connection, inbox.Own.Phone, PcName, inbox.Id, inbox.KeyId, inbox.Key);

#if AUTOMATION_TEST_HOST
        private static string lastQrText;
#endif

        /// <summary>The QR code's text for own storage, locked by the passphrase (Argon2id: a second or so, off the UI thread).</summary>
        private static async Task<string> OwnQrTextAsync(Inbox inbox, string passphrase)
        {
            var payload = OwnPayload(inbox);
            var text = await Task.Run(() => PairingQr.EncodeLocked(payload, passphrase));
#if AUTOMATION_TEST_HOST
            lastQrText = text;
#endif
            return text;
        }

        /// <summary>The 8-letter code over the inbox's folder (protocol §8.3): shown once its slot is made, run until a phone registered.</summary>
        private static async Task PairOwnByCodeAsync(Inbox inbox, Action<string> show, CancellationToken ct)
        {
            var store = inbox.Own.Store;
            var code = await StoragePairing.NewCodeAsync(store, ct) ?? throw new RelayException(System.Net.HttpStatusCode.Conflict, "busy", null);
            activeSlots[code[..3]] = 0;
            try
            {
                show(code);
                var phone = await StoragePairing.RunPcAsync(store, code, OwnStorageQr.Bundle(OwnPayload(inbox)), ct);
                Log.Debug($"phone reading: phone {phone} added by pairing code on own storage");
            }
            finally { activeSlots.TryRemove(code[..3], out _); }
        }

        /// <summary>
        /// A sealed object to the inbox's folder (content, then its marker), then: none of the phones left - deleted again,
        /// false; the document's previous object deleted (a newer version replaces it, protocol §6.4); the clean-up the
        /// relay's server would do run in the background (§6.5).
        /// </summary>
        private static async Task<bool> UploadOwnAsync(AppViewModel app, Inbox inbox, string objectId, byte[] blob, string previousObject)
        {
            var store = inbox.Own.Store;
            await store.CheckId();
            await store.Upload(objectId, blob, DateTimeOffset.UtcNow);
            var devices = await DevicesOf(inbox);
            NotePhones(app, inbox, devices);
            var phones = ActivePhones(devices);
            if (phones.Count == 0)
            {
                try { await store.DeleteObject(objectId, []); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "delete unread: " + ex.Message); }
                return false;
            }
            if (previousObject != null && previousObject != objectId)
            {
                try { await store.DeleteObject(previousObject); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "the previous version: " + ex.Message); }
            }
            _ = Task.Run(async () =>
            {
                try
                {
                    var r = await store.Cleanup(phones, DateTimeOffset.UtcNow, activeSlots.Keys.ToList());
                    Log.Debug($"phone reading: own storage cleaned up ({r.Objects} read, {r.Partial} half written, {r.Acks} acks, {r.Slots} slots)");
                }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "cleaning up own storage: " + ex.Message); }
            });
            return true;
        }

        private static string ExplainStorage(StorageException e) => e.Kind switch
        {
            StorageError.Unauthorized => F("storageUnauthorized"),
            StorageError.Forbidden => F("storageForbidden"),
            StorageError.NotFound => F("storageNotFound"),
            StorageError.Unreachable => F("storageUnreachable"),
            StorageError.Tls => F("storageTls"),
            StorageError.InsecureAddress => F("storageInsecure"),
            StorageError.BadAddress => F("storageBadAddress"),
            StorageError.WrongRegion => string.Format(F("storageWrongRegion"), e.Detail ?? "?"),
            _ => string.Format(F("storageError"), e.Message),
        };

        // ------------------------------------------------------------------------------------------ the storage dialog

#if AUTOMATION_TEST_HOST
        private static PasswordBox openSecretBox, openPhoneSecretBox, openPassphraseBox;
        private static AppContentDialog openDialog;
        // What the storage dialog said last, as a kind (connected, Unauthorized, ...): the cases read it in any language.
        private static string lastStorageResult;

        private static void SetStorageSecret(string value)
        {
            var (which, text) = value.IndexOf(':') is var i and > 0 ? (value[..i], value[(i + 1)..]) : ("secret", value);
            // "qr": the Phone reading dialog's QR code passphrase.
            var box = which == "phone" ? openPhoneSecretBox : which == "qr" ? openPassphraseBox : openSecretBox;
            if (box != null) box.Password = text;
        }

        private static string InboxForTests() => WithStateLock(() =>
        {
            var state = ReadState();
            if (state == null) return "";
            var t = Str(state["t"]) ?? "relay";
            return new JsonObject { ["inbox"] = Str(state["inbox"]), ["t"] = t, ["where"] = t == "relay" ? Str(state["url"]) : OwnStorageDescriptionUnlocked(state) }.ToJsonString();
        });

        private static string OwnStorageDescriptionUnlocked(JsonObject state) =>
            Str(state["connection"]) is { } id ? StorageConnectionStore.All().FirstOrDefault(e => e.Id == id)?.Connection.Describe() ?? "" : "";

        /// <summary>Own storage set from JSON as the dialog's Save and use does (the folder taken over).</summary>
        private static async Task TestStorage(string json)
        {
            testPhone = null;
            try
            {
                var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("not a JSON object");
                var connection = StorageConnection.FromJson(o, Str(o["secret"]) ?? "");
                var id = StorageConnectionStore.Save(null, "", connection);
                (string, string)? phone = Str(o["phoneUser"]) is { Length: > 0 } u ? (u, Str(o["phoneSecret"]) ?? "") : null;
                await inboxLock.WaitAsync();
                try { await OpenOwnInboxAsync(id, StorageConnectionStore.Get(id).Connection, phone); }
                finally { inboxLock.Release(); }
                testPhone = "reset";
            }
            catch (Exception ex) { testPhone = "error: " + ex.Message; }
        }
#endif

        /// <summary>
        /// "Send through your own storage": WebDAV or S3, its fields, the phones' own credentials (recommended), Test
        /// connection, Save and use - which tests first and says what failed, and asks (by a second Save) before taking
        /// over a folder that holds another inbox or leaving phones behind. With own storage set already, "Use Typeleaf's
        /// relay instead" goes back. True when something was chosen.
        /// </summary>
        private static async Task<bool> StorageDialogAsync(AppViewModel app)
        {
            // What is set now: the fields filled in from it (the secret too, masked).
            var state = WithStateLock(ReadState);
            var isOwn = Str(state?["t"]) is "webdav" or "s3";
            StorageConnectionStore.Entry current = null;
            JsonObject currentOwn = null;
            if (isOwn)
            {
                try
                {
                    current = Str(state["connection"]) is { } cid ? StorageConnectionStore.Get(cid) : null;
                    currentOwn = Str(state["inbox"]) is { } iid ? ReadSecrets(iid)?.Own : null;
                }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "reading the storage settings: " + ex.Message); }
            }
            var c = current?.Connection ?? new StorageConnection { Kind = StorageKind.WebDav, Folder = Typedown.Automation.Brand.Name + " Inbox/" };

            TextBox Field(string header, string id, string text, string placeholder = null)
            {
                var box = new TextBox { Header = header, Text = text ?? "", PlaceholderText = placeholder ?? "" };
                AutomationProperties.SetAutomationId(box, id);
                AutomationProperties.SetName(box, header);
                return box;
            }
            PasswordBox Secret(string header, string id, string text)
            {
                var box = new PasswordBox { Header = header, Password = text ?? "" };
                AutomationProperties.SetAutomationId(box, id);
                AutomationProperties.SetName(box, header);
                return box;
            }
            var panel = new StackPanel { Spacing = 8, MaxWidth = 440 };
            panel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("storageIntro"), Opacity = 0.8 });
            var webdav = new RadioButton { Content = F("storageKindWebDav"), GroupName = "phone-storage-kind", IsChecked = c.Kind == StorageKind.WebDav };
            var s3 = new RadioButton { Content = F("storageKindS3"), GroupName = "phone-storage-kind", IsChecked = c.Kind == StorageKind.S3 };
            AutomationProperties.SetAutomationId(webdav, "PhoneStorageWebDav");
            AutomationProperties.SetAutomationId(s3, "PhoneStorageS3");
            panel.Children.Add(webdav);
            panel.Children.Add(s3);
            var url = Field(F("storageUrl"), "PhoneStorageUrl", c.Url, "https://");
            var bucket = Field(F("storageBucket"), "PhoneStorageBucket", c.Bucket);
            var region = Field(F("storageRegion"), "PhoneStorageRegion", c.Region);
            var user = Field(F("storageUser"), "PhoneStorageUser", c.User);
            var secret = Secret(F("storagePassword"), "PhoneStorageSecret", c.Secret);
            var folder = Field(F("storageFolder"), "PhoneStorageFolder", c.Folder);
            var pathStyle = new CheckBox { Content = F("storagePathStyle"), IsChecked = c.PathStyle };
            AutomationProperties.SetAutomationId(pathStyle, "PhoneStoragePathStyle");
            var phoneOwn = PhoneCredentials(currentOwn);
            var phoneCreds = new CheckBox { Content = F("storagePhoneCreds"), IsChecked = phoneOwn != null };
            AutomationProperties.SetAutomationId(phoneCreds, "PhoneStoragePhoneCreds");
            var phoneUser = Field(F("storagePhoneUser"), "PhoneStoragePhoneUser", phoneOwn?.Item1);
            var phoneSecret = Secret(F("storagePhoneSecret"), "PhoneStoragePhoneSecret", phoneOwn?.Item2);
            foreach (var e in new UIElement[] { url, bucket, region, user, secret, folder, pathStyle, phoneCreds, phoneUser, phoneSecret }) panel.Children.Add(e);
            void Follow()
            {
                var isS3 = s3.IsChecked == true;
                url.Header = isS3 ? F("storageEndpoint") : F("storageUrl");
                user.Header = isS3 ? F("storageAccessKey") : F("storageUser");
                secret.Header = isS3 ? F("storageSecretKey") : F("storagePassword");
                foreach (var e in new UIElement[] { bucket, region, pathStyle }) e.Visibility = isS3 ? Visibility.Visible : Visibility.Collapsed;
                phoneUser.Visibility = phoneSecret.Visibility = phoneCreds.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            }
            webdav.Checked += (_, _) => Follow();
            s3.Checked += (_, _) => Follow();
            phoneCreds.Checked += (_, _) => Follow();
            phoneCreds.Unchecked += (_, _) => Follow();
            Follow();
            var test = new Button { Content = F("storageTest") };
            AutomationProperties.SetAutomationId(test, "PhoneStorageTest");
            var result = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAutomationId(result, "PhoneStorageResult");
            panel.Children.Add(test);
            panel.Children.Add(result);
            var useRelay = false;
            var relayLink = new HyperlinkButton { Content = F("useRelay"), Padding = new Thickness(0), Visibility = isOwn ? Visibility.Visible : Visibility.Collapsed };
            AutomationProperties.SetAutomationId(relayLink, "PhoneStorageUseRelay");
            panel.Children.Add(relayLink);
            var scroll = new ScrollViewer { Content = panel, MaxHeight = 520, Padding = new Thickness(0, 0, 14, 0) };

            StorageConnection Read() => new StorageConnection
            {
                Kind = s3.IsChecked == true ? StorageKind.S3 : StorageKind.WebDav, Url = url.Text, User = user.Text, Secret = secret.Password,
                Folder = folder.Text, Bucket = s3.IsChecked == true ? bucket.Text : "", Region = s3.IsChecked == true ? region.Text : "",
                PathStyle = s3.IsChecked == true && pathStyle.IsChecked == true,
            }.Normalized();
            (string, string)? ReadPhone() => phoneCreds.IsChecked == true && phoneUser.Text.Trim().Length > 0 ? (phoneUser.Text.Trim(), phoneSecret.Password) : null;
            void Say(string text, bool ok, string kind = null)
            {
#if AUTOMATION_TEST_HOST
                lastStorageResult = kind ?? (ok ? "ok" : "error");
#endif
                result.Text = text;
                if (ok) result.ClearValue(TextBlock.ForegroundProperty);
                else if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var brush) && brush is Microsoft.UI.Xaml.Media.Brush b) result.Foreground = b;
            }
            async Task<StorageClient> Tested(StorageConnection connection)
            {
                if (connection.Url.Length == 0 || connection.User.Length == 0 || connection.Secret.Length == 0 || (connection.Kind == StorageKind.S3 && connection.Bucket.Length == 0))
                {
                    Say(F("storageMissing"), false, "missing");
                    return null;
                }
                Say(F("storageTesting"), true, "testing");
                try
                {
                    var client = StorageClient.Create(storageHttp, connection);
                    var r = await client.Test();
                    Say(string.Format(F("storageOk"), (int)r.Elapsed.TotalMilliseconds), true, "connected");
                    return client;
                }
                catch (Exception ex) when (ex is StorageException or InvalidOperationException or UriFormatException)
                {
                    Log.WriteLocal("PhoneReading", "storage test: " + ex.Message);
                    Say(ex is StorageException se ? ExplainStorage(se) : F("storageBadAddress"), false, ex is StorageException k ? k.Kind.ToString() : "BadAddress");
                    return null;
                }
            }
            test.Click += async (_, _) => { test.IsEnabled = false; try { await Tested(Read()); } finally { test.IsEnabled = true; } };

            var dialog = AppContentDialog.Create(F("storageTitle"), scroll, F("cancel"), F("storageSave"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.Loaded += (_, _) => { if (dialog.PrimaryButton is { } save) AutomationProperties.SetAutomationId(save, "PhoneStorageSave"); };
            relayLink.Click += (_, _) => { useRelay = true; dialog.Hide(); };
            var saved = false;
            string confirmed = null;
            dialog.PrimaryButtonClick += async (_, e) =>
            {
                // Kept open while it works (the click's own answer is synchronous): closed by Hide once saved.
                e.Cancel = true;
                dialog.IsPrimaryButtonEnabled = false;
                try
                {
                    var connection = Read();
                    var phone = ReadPhone();
                    var client = await Tested(connection);
                    if (client == null) return;
                    var found = await StorageInbox.ReadId(client);
                    var sameFolder = current != null && current.Connection.Kind == connection.Kind && current.Connection.Url == connection.Url
                        && current.Connection.Bucket == connection.Bucket && current.Connection.Folder == connection.Folder;
                    var ownInbox = Str(state?["inbox"]);
                    if (sameFolder && found != null && found == ownInbox)
                    {
                        // The same inbox: new credentials kept, nothing else changes.
                        StorageConnectionStore.Save(current.Id, current.Name, connection);
                        var s = ReadSecrets(ownInbox);
                        var own = (JsonObject)s.Own.DeepClone();
                        own.Remove("phoneUser"); own.Remove("phoneSecret");
                        if (phone is { } p) { own["phoneUser"] = p.Item1; own["phoneSecret"] = p.Item2; }
                        WriteSecrets(ownInbox, s with { Own = own });
                        saved = true;
                        dialog.Hide();
                        return;
                    }
                    var phones = (state?["phones"] as JsonArray)?.Count ?? 0;
                    var warning = found != null && found != ownInbox ? F("storageReplace") : phones > 0 ? F("storageSwitch") : null;
                    var key = connection.ToJson().ToJsonString();
                    if (warning != null && confirmed != key)
                    {
                        confirmed = key;
                        Say(warning, false, "confirm");
                        return;
                    }
                    var id = StorageConnectionStore.Save(current?.Id, current?.Name ?? "", connection);
                    await inboxLock.WaitAsync();
                    try { await OpenOwnInboxAsync(id, connection, phone); }
                    finally { inboxLock.Release(); }
                    saved = true;
                    dialog.Hide();
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("PhoneReading", "saving own storage: " + ex);
                    Say(Explain(ex), false);
                }
                finally { dialog.IsPrimaryButtonEnabled = true; }
            };
#if AUTOMATION_TEST_HOST
            openDialog = dialog;
            openSecretBox = secret;
            openPhoneSecretBox = phoneSecret;
#endif
            try { await dialog.ShowAsync(app.XamlRoot); }
            finally
            {
#if AUTOMATION_TEST_HOST
                openSecretBox = openPhoneSecretBox = null;
#endif
            }
            if (useRelay)
            {
                if (!await RelayConsentAsync(app, true)) return false;
                await inboxLock.WaitAsync();
                try { await OpenInboxAsync(); }
                finally { inboxLock.Release(); }
                Log.Debug("phone reading: back to the relay");
                return true;
            }
            Log.Debug("phone reading: own storage " + (saved ? "saved" : "not changed"));
            return saved;
        }
    }
}
#endif
