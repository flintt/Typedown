using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Automation;
using Newtonsoft.Json.Linq;

/// <summary>
/// PR28 (the user, 2026-12-02/03): Phone reading.
/// - A tab's right-click menu offers Send to phone.
/// - The Phone reading dialog says where the phone app comes from - a link to typeleaf.uk/phone with a QR code of it -
///   while no phone is added; once a phone is added (a test phone joins the inbox on the relay) the row goes, and a
///   dialog opened again has it hidden from the start (the user, 2026-12-03).
/// - Closed by its guide link, the dialog goes, the guide's phone page opens, and no watcher for a new phone is left
///   running (2026-12-02: one left by that link asked the relay every 3 seconds for hours, as Hide() never ended ShowAsync).
/// - Send to phone from another tab's menu, and from a file's menu in the folder tree, sends that document and leaves the
///   reader on the document they were on, with no tab left for the file sent (the user, 2026-12-03: it opened the file).
/// The test phone is removed again at the end, so the next run starts with no phone.
/// </summary>
internal static partial class Program
{
    private static async Task PR28(List<string> notes)
    {
        using var c = await Session("e2e PR28");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"pr28-{run}.md", "# PR28 tab\n\nsent to a phone\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var reading = Fixture($"pr28r-{run}.md", "# PR28 reading\n\nthe document the reader is on\n");
        var readingId = await Open(c, reading);
        var folder = Path.Combine(Path.GetDirectoryName(file)!, $"pr28-tree-{run}");
        Directory.CreateDirectory(folder);
        var treeFile = Path.Combine(folder, $"pr28t-{run}.md");
        File.WriteAllText(treeFile, "# PR28 tree\n\nsent from the folder tree\n");
        await c.Call("test.settings.set", new { windowId, name = "AlwaysShowTabBar", value = true });
        string? phone = null;

        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        async Task<string> Active() => (string?)(await Docs()).FirstOrDefault(d => (bool?)d["active"] == true)?["path"] ?? "";
        async Task<string> TestPhone() => await EditionGet(c, windowId, "phone.testPhone");
        async Task<string> SentText(string heading)
        {
            var text = "";
            await Eventually(() =>
            {
                text = FindIn(window, "PhoneSentNoticeText")?.Current.Name ?? "";
                return Task.FromResult(text.Contains(heading));
            }, 60000, 300);
            return text;
        }
        try
        {
            // A tab's menu: Send to phone among the file's entries.
            AutomationElement? TabOf(string part) => Deep.All(AutomationElement.FromHandle(window),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)).Cast<AutomationElement>()
                .FirstOrDefault(t => t.Current.Name.Contains(part));
            AutomationElement? tab = null;
            await Eventually(() => Task.FromResult((tab = TabOf($"pr28-{run}")) != null), 5000);
            Check(tab != null, "the document's tab is in the strip");
            await Click(window, tab!, Mouse.Right);
            await Task.Delay(600);
            var send = await MenuEntry(window, "TabSendToPhoneItem");
            Check(send != null && send.Current.IsEnabled, "a tab's menu offers Send to phone");
            notes.Add("tab menu: " + send?.Current.Name);
            await CloseMenus();

            // The relay agreed to (PR29 covers the asking), then a new test inbox (the test PC's credential locker keeps
            // entries from earlier runs, its state file goes).
            await c.Call("test.edition.set", new { windowId, name = "phone.consent", value = "given" });
            await c.Call("test.edition.set", new { windowId, name = "phone.reset" });
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            Check(await TestPhone() == "reset", "a new test inbox: " + await TestPhone());

            // The dialog with no phone: where the phone app comes from.
            await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
            var link = await WaitFor(window, "PhoneAppPage", 15000);
            Check(link.Current.Name.Contains("typeleaf.uk/phone"), "the dialog links the phone app's page: " + link.Current.Name);
            var qr = Deep.All(AutomationElement.FromHandle(window), new PropertyCondition(AutomationElement.NameProperty, "https://typeleaf.uk/phone"))
                .Cast<AutomationElement>().FirstOrDefault();
            Check(qr != null, "with a QR code of it");
            await Task.Delay(1500);
            notes.Add("watchers with the dialog open: " + await EditionGet(c, windowId, "phone.watchers"));
            notes.Add("shot, the dialog: " + Screenshot("PR28-1-dialog"));
            // A phone not added yet: the dialog opens on adding one, its QR code whole in the dialog and no pairing code
            // beside it (the user, 2026-12-04: both were offered, the code cut off).
            Check(await EditionGet(c, windowId, "phone.mode") == "qr", "no phone yet: the dialog shows the QR code: " + await EditionGet(c, windowId, "phone.mode"));
            Check(QrWhole(window, out var qrSays), "the QR code is whole inside the dialog: " + qrSays);
            Check(FindIn(window, "PhonePairingCode") == null && FindIn(window, "PhoneUseQr") == null, "no pairing code beside the QR code");
            // The pairing code instead, by a real click on its link: the QR code goes, a way back to it is offered.
            await Click(window, await WaitFor(window, "PhoneUseCode"));
            var code = "";
            await Eventually(() => Task.FromResult((code = FindIn(window, "PhonePairingCode")?.Current.Name ?? "").Length == 9), 20000, 300);
            Check(code.Length == 9, "Use a pairing code shows one: " + code);
            Check(FindIn(window, "PhoneQrImage") == null && FindIn(window, "PhoneUseCode") == null, "with the pairing code up, no QR code and no second link to one");
            Check(FindIn(window, "PhoneUseQr") != null, "a link back to the QR code");
            notes.Add("shot, the pairing code: " + Screenshot("PR28-1b-code"));
            await Click(window, await WaitFor(window, "PhoneUseQr"));
            await Eventually(async () => await EditionGet(c, windowId, "phone.mode") == "qr" && FindIn(window, "PhoneQrImage") != null, 15000, 300);
            Check(FindIn(window, "PhonePairingCode") == null, "back to the QR code: the pairing code is gone");

            // A phone joins the inbox on the relay: the dialog's watcher sees it and the app's row goes.
            await c.Call("test.edition.set", new { windowId, name = "phone.addTestPhone" });
            await Eventually(async () => (await TestPhone()) != "", 30000, 300);
            phone = await TestPhone();
            Check(!phone.StartsWith("error") && phone.Length == 26, "a test phone joins the inbox: " + phone);
            var gone = await Eventually(() => Task.FromResult(FindIn(window, "PhoneAppPage") == null), 20000, 300);
            Check(gone, "the phone app's row goes once a phone is added");
            Check(FindIn(window, "PhoneReadingGuide") != null, "the dialog itself is still open");
            notes.Add("shot, a phone added: " + Screenshot("PR28-2-phone-added"));

            // Closed by its guide link: the dialog goes, the guide's page opens, no watcher is left.
            Invoke(await WaitFor(window, "PhoneReadingGuide"));
            await WaitGone(window, "PhoneReadingGuide");
            var opened = await Eventually(async () => (await Docs()).Any(d => ((string?)d["path"] ?? "").Contains("user-guide.phone")), 10000);
            Check(opened, "the guide link opens the guide's phone page");
            var none = await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000);
            Check(none, "no watcher left once the dialog is closed by its guide link: " + await EditionGet(c, windowId, "phone.watchers"));

            // Opened again with a phone added: the row is hidden from the start.
            await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
            await WaitFor(window, "PhoneReadingGuide", 15000);
            Check(FindIn(window, "PhoneAppPage") == null, "a dialog opened with a phone added has no phone app row");
            Invoke(await WaitFor(window, "PhoneReadingGuide"));
            await WaitGone(window, "PhoneReadingGuide");
            await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000);

            // Send to phone from another tab's menu: sent, and the reader stays on their document.
            await c.Call("document.focus", new { documentId = readingId });
            Check(await Eventually(async () => (await Active()).Contains($"pr28r-{run}"), 5000), "the reader is on their document");
            var tabsBefore = (await Docs()).Count;
            await Eventually(() => Task.FromResult((tab = TabOf($"pr28-{run}")) != null), 5000);
            await Click(window, tab!, Mouse.Right);
            await Task.Delay(600);
            Invoke((await MenuEntry(window, "TabSendToPhoneItem"))!);
            var sentTab = await SentText("PR28 tab");
            Check(sentTab.Contains("PR28 tab"), "the tab's document is sent: " + sentTab);
            await Task.Delay(800);
            var afterTab = await Active();
            Check(afterTab.Contains($"pr28r-{run}"), "after a tab's Send to phone the reader is still on their document: " + Path.GetFileName(afterTab));
            Check((await Docs()).Count == tabsBefore, "no tab opened or closed by it");

            // Send to phone from a file's menu in the folder tree: a file not open is sent, no tab is left for it.
            Check((bool)(await c.Call("test.folder.open", new { windowId, path = folder }))["opened"]!, "the folder opens in the tree");
            // The tree, not a folder search a case before left open over it (FQ01 just before, job 850).
            await CloseFolderSearch(window);
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            AutomationElement? row = null;
            await Eventually(() => Task.FromResult((row = Deep.All(AutomationElement.FromHandle(window),
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem)).Cast<AutomationElement>()
                .FirstOrDefault(e => (e.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Text))?.Current.Name
                    ?? e.Current.Name).Contains($"pr28t-{run}"))) != null), 10000);
            Check(row != null, "the file's row is in the tree");
            await Click(window, row!, Mouse.Right);
            await Task.Delay(600);
            var treeSend = await MenuEntry(window, "TreeSendToPhoneItem");
            Check(treeSend != null, "a file's menu in the tree offers Send to phone");
            Invoke(treeSend!);
            var sentTree = await SentText("PR28 tree");
            Check(sentTree.Contains("PR28 tree"), "the tree's file is sent: " + sentTree);
            await Task.Delay(800);
            var afterTree = await Active();
            Check(afterTree.Contains($"pr28r-{run}"), "after the tree's Send to phone the reader is still on their document: " + Path.GetFileName(afterTree));
            Check(!(await Docs()).Any(d => ((string?)d["path"] ?? "").Contains($"pr28t-{run}")), "no tab is left for the file sent from the tree");
            notes.Add("shot, after the sends: " + Screenshot("PR28-3-after-sends"));
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            if (phone != null && phone.Length == 26)
            {
                // The inbox as it was found: the test phone removed (the next run starts with no phone).
                try
                {
                    await c.Call("test.edition.set", new { windowId, name = "phone.removeTestPhone", value = phone });
                    await Eventually(async () => (await TestPhone()) == "removed", 30000, 300);
                    notes.Add("test phone: " + await TestPhone());
                }
                catch (Exception ex) { notes.Add("test phone not removed: " + ex.Message); }
            }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
            try { await c.Call("document.close", new { documentId = readingId }); } catch { }
        }
    }

    /// <summary>
    /// PR29 (the user, 2026-12-03, Send to phone common to Typedown): nothing reaches the relay before the reader agrees -
    /// the first use asks (what the relay is, its limits, the privacy policy); Not now leaves no dialog, no watcher and no
    /// consent; Turn on goes on to the Phone reading dialog. Settings > Export > Send to phone, switched off on the page
    /// itself, takes away the tab menu's entry and the status bar icon, and an entry used anyway does nothing; on again,
    /// they are back.
    /// </summary>
    private static async Task PR29(List<string> notes)
    {
        using var c = await Session("e2e PR29");
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        var file = Fixture($"pr29-{run}.md", "# PR29\n\nconsent and the switch\n");
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await c.Call("test.settings.set", new { windowId, name = "AlwaysShowTabBar", value = true });
        async Task<string> Consented() => await EditionGet(c, windowId, "phone.consented");
        async Task<JArray> Docs() => (JArray)(await c.Call("document.list", new { windowId }))["documents"]!;
        // The question's own buttons by their text (the test host speaks English): "CloseButton" is a tab's and the find
        // panel's id too, and the first one found was not the dialog's (job 809).
        async Task<AutomationElement> DialogButton(string text)
        {
            AutomationElement? button = null;
            await Eventually(() => Task.FromResult((button = Deep.All(AutomationElement.FromHandle(window),
                new AndCondition(new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.NameProperty, text))).Cast<AutomationElement>().FirstOrDefault()) != null), 5000);
            Check(button != null, $"the question has a '{text}' button");
            return button!;
        }
        AutomationElement? TabOf(string part) => Deep.All(AutomationElement.FromHandle(window),
            new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem)).Cast<AutomationElement>()
            .FirstOrDefault(t => t.Current.Name.Contains(part));
        async Task<bool> TabMenuOffersSend()
        {
            AutomationElement? tab = null;
            await Eventually(() => Task.FromResult((tab = TabOf($"pr29-{run}")) != null), 5000);
            Check(tab != null, "the document's tab is in the strip");
            await Click(window, tab!, Mouse.Right);
            await Task.Delay(600);
            var entry = FindIn(window, "TabSendToPhoneItem");
            await CloseMenus();
            return entry != null;
        }
        async Task Toggle(bool on)
        {
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(300);
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Export" });
            var toggle = await WaitFor(window, "SendToPhoneToggle", 10000);
            var pattern = (TogglePattern)toggle.GetCurrentPattern(TogglePattern.Pattern);
            if ((pattern.Current.ToggleState == ToggleState.On) != on) pattern.Toggle();
            await Eventually(() => Task.FromResult((pattern.Current.ToggleState == ToggleState.On) == on), 3000);
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(500);
        }
        try
        {
            // Asked at the first use, even with an inbox here (a test PC has one): Not now.
            await c.Call("test.edition.set", new { windowId, name = "phone.consent", value = "ask" });
            await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
            await WaitFor(window, "PhoneConsentNoWarranty", 15000);
            // (The question's panel is not in the automation tree - a layout panel - its link and text are.)
            Check(FindIn(window, "PhoneConsentText") != null, "the question says what the relay is, and that it is not guaranteed");
            Check(FindIn(window, "PhoneWhere") == null, "no Phone reading dialog before the answer");
            notes.Add("shot, the question: " + Screenshot("PR29-1-consent"));
            Invoke(await DialogButton("Not now"));
            await WaitGone(window, "PhoneConsentNoWarranty", 5000);
            await Task.Delay(1500);
            Check(FindIn(window, "PhoneWhere") == null, "Not now: no Phone reading dialog");
            Check(await EditionGet(c, windowId, "phone.watchers") == "0", "Not now: nothing watches the relay");
            Check(await Consented() == "false", "Not now: not agreed");

            // Asked again at the next use: Turn on goes on to the dialog.
            await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
            await WaitFor(window, "PhoneConsentNoWarranty", 15000);
            Invoke(await DialogButton("Turn on"));
            await WaitFor(window, "PhoneWhere", 15000);
            Check(await Consented() == "true", "Turn on: agreed, once");
            await c.Call("test.edition.set", new { windowId, name = "phone.closeDialog", value = "" });
            await WaitGone(window, "PhoneWhere");
            await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000);

            // The switch, on the settings page: off takes the entries away.
            Check(await TabMenuOffersSend(), "on: a tab's menu offers Send to phone");
            Check(FindIn(window, "SendToPhoneStatus") != null, "on: the status bar has the phone icon");
            await Toggle(false);
            Check((bool?)(await c.Call("test.settings.get", new { windowId, name = "SendToPhone" }))["value"] == false, "the page's switch turns the setting off");
            Check(!await TabMenuOffersSend(), "off: a tab's menu has no Send to phone");
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SendToPhoneStatus") == null), 3000), "off: no phone icon in the status bar");
            await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
            await Task.Delay(2000);
            Check(FindIn(window, "PhoneWhere") == null && FindIn(window, "PhoneConsentNoWarranty") == null, "off: an entry used anyway opens nothing");
            notes.Add("shot, switched off: " + Screenshot("PR29-2-off"));

            // On again: back.
            await Toggle(true);
            Check(await TabMenuOffersSend(), "on again: a tab's menu offers Send to phone");
            Check(await Eventually(() => Task.FromResult(FindIn(window, "SendToPhoneStatus") != null), 3000), "on again: the phone icon is back");

            // In Chinese, for a person to look at (the user, 2026-12-03: the texts were never seen in the app): the
            // question, a tab's menu with the entry's text, Settings > Export with the switch's.
            var language = (string?)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"];
            try
            {
                await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                await Task.Delay(1500);
                await c.Call("test.settings.set", new { windowId, name = "Language", value = "zh-Hans" });
                await Task.Delay(1500);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(2000);
                window = await WindowOf(windowId, c);
                await c.Call("test.edition.set", new { windowId, name = "phone.consent", value = "ask" });
                await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
                await WaitFor(window, "PhoneConsentNoWarranty", 15000);
                notes.Add("shot, zh-Hans, the question: " + Screenshot("PR29-3-zh-consent"));
                Invoke(await DialogButton("暂不"));
                await WaitGone(window, "PhoneConsentNoWarranty", 5000);
                await c.Call("test.edition.set", new { windowId, name = "phone.consent", value = "given" });
                // The guide in the language switched to, not the one the app started with (the user, 2026-12-03: English
                // chosen on a Chinese system, the Chinese page opened).
                await c.Call("test.edition.set", new { windowId, name = "phone.pairing" });
                // No phone: the dialog opens on adding one, the guide link below the list once that is put away.
                await WaitFor(window, "PhoneWhere", 15000);
                // It goes on to adding a phone once it has read the list (none): put away, then the guide link.
                var adding = await Eventually(async () => await EditionGet(c, windowId, "phone.mode") is "qr" or "passphrase", 15000, 200);
                if (adding) Invoke(await WaitFor(window, "PhoneAddCancel", 5000));
                Invoke(await WaitFor(window, "PhoneReadingGuide", 15000));
                await WaitGone(window, "PhoneReadingGuide");
                // (The English page opened earlier in this case is still open: the Chinese one is looked for, not the first.)
                var zhOpened = await Eventually(async () => (await Docs()).Any(d => Path.GetFileName((string?)d["path"] ?? "") == "user-guide.phone.md"), 10000);
                var pages = string.Join(", ", (await Docs()).Select(d => Path.GetFileName((string?)d["path"] ?? "")).Where(n => n.StartsWith("user-guide.phone")));
                Check(zhOpened, $"switched to Chinese while running, the guide link opens the Chinese page (open: {pages})");
                await Eventually(async () => await EditionGet(c, windowId, "phone.watchers") == "0", 8000);
                AutomationElement? zhTab = null;
                await Eventually(() => Task.FromResult((zhTab = TabOf($"pr29-{run}")) != null), 5000);
                await Click(window, zhTab!, Mouse.Right);
                await Task.Delay(800);
                var zhEntry = FindIn(window, "TabSendToPhoneItem");
                notes.Add($"zh-Hans, the tab menu's entry: {zhEntry?.Current.Name}");
                notes.Add("shot, zh-Hans, a tab's menu: " + Screenshot("PR29-4-zh-tab-menu"));
                Check(zhEntry != null && zhEntry.Current.Name == "发送到手机", $"in Chinese the tab menu's entry reads 发送到手机 (not a key): {zhEntry?.Current.Name}");
                await CloseMenus();
                await c.Call("test.window.navigate", new { windowId, route = "Settings/Export" });
                await WaitFor(window, "SendToPhoneToggle", 10000);
                await Task.Delay(800);
                notes.Add("shot, zh-Hans, Settings > Export: " + Screenshot("PR29-5-zh-settings"));
            }
            finally
            {
                try { await CloseMenus(); } catch { }
                await c.Call("test.window.navigate", new { windowId, route = "Settings" });
                await Task.Delay(1000);
                await c.Call("test.settings.set", new { windowId, name = "Language", value = language ?? "" });
                await Task.Delay(1500);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(1500);
            }
        }
        finally
        {
            try { await CloseMenus(); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SendToPhone", value = true }); } catch { }
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }
}
