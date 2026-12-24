using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Typedown.Automation;

// End-to-end cases against a running automation test host. Every case checks the API's answer, the revision the
// window holds and the bytes on disk; interleavings are forced with test.barrier.* (arm -> wait until hit -> act ->
// release), never with sleeps; a person's keystroke is real input (SendInput) into the window.
//
//   Typedown.AutomationE2E --root <test data root> --pid <host process id> --fixtures <dir> --out <result.json>

internal static partial class Program
{
    private sealed class NoHandler : IJsonRpcHandler
    {
        public Task<JToken?> HandleRequestAsync(JsonRpcRequest r, CancellationToken ct) => throw new AutomationException(AutomationErrorKind.method_not_found, "no");
        public Task HandleNotificationAsync(JsonRpcRequest n, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class Client : IDisposable
    {
        private readonly NamedPipeClientStream pipe;
        public readonly JsonRpcConnection Connection;
        private readonly Task running;

        public Client(string endpoint)
        {
            pipe = new NamedPipeClientStream(".", endpoint, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(1000);
            Connection = new JsonRpcConnection(new MessageFraming(pipe, 64L << 20), new NoHandler());
            running = Connection.RunAsync();
        }

        public async Task<JToken> Call(string method, object? parameters = null)
        {
            var p = parameters == null ? null : JToken.FromObject(parameters);
            return (await Connection.SendRequestAsync(method, p).WaitAsync(TimeSpan.FromSeconds(60)))!;
        }

        public async Task<int> ErrorCode(string method, object? parameters = null)
        {
            try { await Call(method, parameters); return 0; }
            catch (JsonRpcRemoteException e) { return e.Code; }
        }

        public async Task<string?> ErrorKind(string method, object? parameters = null)
        {
            try { await Call(method, parameters); return null; }
            catch (JsonRpcRemoteException e) { return (string?)e.ErrorData?["kind"]; }
        }

        public void Dispose() { Connection.Dispose(); pipe.Dispose(); }
    }

    private static readonly List<JObject> results = new();
    private static string outputDir = ".";
    private static string outputFile = "";
    private static DateTime runStarted;
    private static string[]? only;

    /// <summary>A picture of the screen next to result.json, for a failure that depends on what is shown.</summary>
    private static string Screenshot(string name)
    {
        try
        {
            var bounds = System.Windows.Forms.Screen.PrimaryScreen!.Bounds;
            using var bitmap = new System.Drawing.Bitmap(bounds.Width, bounds.Height);
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(bounds.Location, System.Drawing.Point.Empty, bounds.Size);
            var path = Path.Combine(outputDir, name + ".png");
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return path;
        }
        catch (Exception e) { return "no screenshot: " + e.Message; }
    }
    private static string hostExe = "";
    private static string testRoot = "";
    private static string endpoint = "";
    private static int hostPid;
    private static string fixtures = "";

    /// <summary>The cases an edition adds, run before the last one (Q01 ends the test host).</summary>
    static partial void EditionCases(List<(string Name, Func<List<string>, Task> Run)> cases);

    private static async Task<int> Main(string[] args)
    {
        string Arg(string name) => args[Array.IndexOf(args, name) + 1];
        var root = Arg("--root");
        hostPid = int.Parse(Arg("--pid"));
        hostExe = Arg("--exe");
        testRoot = root;
        fixtures = Arg("--fixtures");
        var output = Arg("--out");
        outputDir = Path.GetDirectoryName(Path.GetFullPath(output))!;
        outputFile = output;
        // Names, or selectors (@quick, @outline, ...: CaseCatalog), or both.
        only = args.Contains("--only") ? CaseCatalog.Expand(Arg("--only").Split(',')) : null;
        var started = runStarted = DateTime.UtcNow;
        var environmentError = (string?)null;
        try
        {
            var endpointFile = Path.Combine(root, "automation-endpoint.txt");
            endpoint = await ReadEndpointFile(endpointFile) ?? throw new InvalidOperationException("the test host never published its endpoint");

            using (var probe = await Connect())
            {
                var init = await Initialize(probe, "e2e-probe");
                if ((string?)init["server"]?["buildType"] != BuildTypes.AutomationTestHost)
                    throw new InvalidOperationException($"connected to a '{init["server"]?["buildType"]}' build, not the automation test host");
                await WaitForWindow(probe);
            }

            await Case("S0 open, write, read back exactly, save bytes, stale write refused", S0);
            await Case("S1 a real keystroke is an edit of the reader: revision advances, the text is in", S1);
            await Case("R01 a write held after its flush while the reader switches tabs never writes the other document", R01);
            await Case("R02 undo and redo stay in their own document", R02);
            await Case("R03 a keystroke while a saving write is held: the saved file is the written revision, the keystroke is kept", R03);
            await Case("B01 settings: one window's change reaches the other window; window modes stay with their window", B01);
            await Case("S2 settings.set reaches every window and the settings file; a stale revision is refused", S2);
            await Case("S3 the newer settings: language, tab size, compact mode and word count reach the window and go back", S3);
            await Case("V01 window.setView: source mode with the outline in a restored 1100x720 window, then reading; a mode switch waits for a held write", V01);
            await Case("N01 back from the settings page (the editor page loads again), a file opened at once is read and written without a timeout", N01);
            await Case("K01 a font size changed through the API while the reader types: the keys still reach the page", K01);
            await Case("B02 an open settings page shows a font size changed from elsewhere", B02);
            await Case("F01 a written document with protected payloads keeps every one of them through a real first keystroke", F01);
            await Case("F02 the first-edit warning for unsafe HTML stays briefly, then closes by itself", F02);
            await Case("F03 the first-edit warning: not for a list Muya numbers on; \"Don't show again for this document\" mutes that document only, by its path, through a rename and a save as; Settings > Editor turns it off for every document", F03);
            await Case("M01 a written text survives visual, reading and source mode switches byte for byte, then saves exactly", M01);
            await Case("P01 awaitPresentation: a revealed write in a background tab of a minimized window reports it drawn; it needs reveal", P01);
            await Case("W01 the editor page reloads after it applied a write and before the commit: nothing is committed, host and page agree", W01);
            await Case("W02 a mode switch while a write is held after the page applied it: the write commits and every mode shows it", W02);
            await Case("W03 the tab switched away and back while a write is held: refused and restored; switched away only: committed into the tab", W03);
            await Case("W04 a document written its own way (a ragged table, runs of blank lines, * items, spaces at line ends, == marks, a diagram): a line struck through with replaceText and five lines changed with replace, no policy, both written; the file the text asked for, byte for byte", W04);
            await Case("MC01 typedownctl mcp as its own process: read, replace text with reveal, a stale revision is a conflict that says to read again", MC01);
            await Case("EX01 the PowerShell and Python client examples edit through the real pipe", EX01);
            await Case("EQ01 the equivalence scenario (compared with the Uno edition's answers offline)", EQ01);
            await Case("R04 untitled and background documents come back from their backups after a kill, each its own", R04);
            await Case("C01 document.close: a saved document closes, an unsaved one (a fresh keystroke too) is refused, the last one leaves an empty document", C01);
            await Case("Q02 a window closed at once after it opened (its web view still being created): the process lives on", Q02);
            await Case("WC01 windows opened and closed again and again, each closed as its page scrolls and a script call is on its way: the process lives on", WC01);
            await Case("D01 the window's UI thread runs every callback posted to it, from many threads at once", D01);
            await Case("K02 Ctrl+, twice opens and closes the settings: the caret and the keyboard are where they were", K02);
            await Case("CM01 in compact mode the settings have no title bar: they start at the window's top, their top strip drags the window, their back button goes back to the editor page as it was", CM01);
            await Case("SH01 Ctrl+, held down opens the settings once - no going in and out until the app hangs and falls over - and types no comma", SH01);
            await Case("NT01 Ctrl+, into the settings and out again, measured: when each page is seen and the host's steps (made, laid out, drawn), with the page animation on and off; notes only, no limit yet", NT01);
            await Case("JU01 a long document comes back where it was without the page moving - switched back to in its tab, and opened in a window of its own as the start-up restores it", JU01);
            await Case("K04 a window just opened takes the keys at once: a letter typed without a click reaches the document", K04);
            await Case("K05 a new tab (the + button, Ctrl+N) and a tab clicked in the strip take the keys at once, without a click in the text", K05);
            await Case("TW01 the mouse wheel over the tab strip stops at the first and last tab with the option off, and goes round with it on", TW01);
            await Case("TL01 keys typed at once after Ctrl+N, a tab clicked, Ctrl+Tab, the + button, Ctrl+Shift+H and a long document's tab clicked go into the tab shown, in order, Enter and Chinese text too; the document left is unchanged", TL01);
            await Case("K06 after closing a tab, a menu command, a mode switch, an outline jump, closing the find bar or a dialog, and Ctrl+Tab, the keys go to the document without a click", K06);
            await Case("K03 the same with an untitled document (no per-file caret memory)", K03);
            await Case("FS01 in full screen the main page starts at the top edge of the screen", FS01);
            await Case("FS03 in full screen the pointer at the top edge reveals the menu bar every time, and it hides when the pointer leaves", FS03);
            await Case("MB01 a menu open while the title bar is clicked or dragged closes: the File menu and the editor's context menu", MB01);
            await Case("WV01 the editor comes back after its web view's browser process ends: the document on the page again, taking edits", WV01);
            await Case("WS01 local images work with browser isolation and cannot be fetched as text or executed", WS01);
            await Case("WS02 what the page's isolation changes: local audio, video, a local page in a frame, a picture over 32 MB, local files in the person's CSS (noted, not checked)", WS02);
            await Case("SF01 a window opening under the dark theme shows no light frame in its first two seconds on screen", SF01);
            await Case("SF03 a window opening under the light theme shows no dark frame on its way: sampled from the screen for two seconds, none over a quarter dark", SF03);
            await Case("SF04 a cold start restoring three tabs under the light Apricot theme shows no dark frame, Windows' apps dark and light: sampled from the process's start for five seconds", SF04);
            await Case("SF05 a cold start restoring three tabs under the Sepia theme shows no white frame, Windows' apps dark and light: sampled from the process's start for five seconds", SF05);
            await Case("SF06 a cold start restoring three tabs under the built-in Dark theme shows no light frame, \"Opening...\" on a dark page, Windows' apps dark and light: sampled from the process's start for five seconds", SF06);
            await Case("LU01 Alt+0 after Ctrl+N goes back to the document the new one was made from, not the tab before the last switch", LU01);
            await Case("PE01 Scroll past the end in the app: a long document scrolled to the bottom brings its last line to the middle; off, it stays at the bottom", PE01);
            await Case("EN01 files in GB18030, Big5, Shift-JIS, EUC-JP, EUC-KR, Windows-1252/1251 and unmarked UTF-16 open as written, the status bar names the encoding, and a save keeps it", EN01);
            await Case("PT01 a .txt is shown as it is: as prose in visual mode and as code in source mode, no Markdown parsed or highlighted in either, a save changes the key typed alone; a .json and an .ini plain too, the .ini's BOM and CRLF kept", PT01);
            await Case("LR01 a list item dragged by its handle with the mouse: to the top, then right under the item above (saved with both moves, one undo takes the last back); into another list two paragraphs below, out of the lists between two paragraphs, and to the window's bottom edge, which scrolls to a list off the screen - each checked in the Markdown and put back whole by one undo", LR01);
            await Case("TR01 closing the tab shown goes back to the tab used before it, not to its neighbour", TR01);
            await Case("SF02 a long document under a dark custom theme (Dracula): leaving the settings and a window opening with it show the theme's colour, never light or the app's dark colour", SF02);
            await Case("WV02 without the WebView2 runtime the install window comes up with the download; a setup that installs it goes on to the main window", WV02);
            await Case("WV03 a setup that did not install the WebView2 runtime leaves the install window saying so, with the download; Cancel ends the start", WV03);
            await Case("LG01 after the language is changed through the API, no Chinese or Japanese is left on the main window, the home page or the settings page", LG01);
            await Case("LG02 the Chinese View menu after a language switch (zh -> en with menus opened -> zh; zh -> en -> zh; started in en -> zh) looks as in a test host started in Chinese, the real mouse opening it", LG02);
            await Case("DL01 the debug log holds no document text: a document with marker words opened, switched away from and back, outlined, read, typed into, searched, pasted into and exported, and none of its words in debug.log", DL01);
            await Case("HM01 Help > User guide opens the user guide in the interface's language, Help > About the About page", HM01);
            await Case("FS02 out of full screen the window is dragged by its title bar again at once (with the title row, and in compact mode by the menu row)", FS02);
            await Case("PU01 PlantUML is not drawn by default (nothing goes to plantuml.com, the block says so); turned on it is, by the server set if one is, off again it is not", PU01);
            await Case("RV01 reveal: \"change\" scrolls a change off screen into view, the caret where it was; \"document\" leaves the page", RV01);
            await Case("IU01 File > Upload local images (PowerShell): each file uploaded once, every use replaced in one undo step, web, missing and code left alone", IU01);
            await Case("IU11 File > Upload local images sends only pictures: a key file the document names, as it is or renamed .png, stays where it is and is named in the result; a picture outside the document's folder is listed before the upload", IU11);
            await Case("IU03 a window that has not used the upload service yet finds the configuration at once (it said none until the database was read)", IU03);
            await Case("IU02 File > Upload local images to an S3 bucket (rclone serve s3): signed PUT, the object reads back, a wrong secret changes nothing, the secret is not stored in plain text", IU02);
            await Case("IU04 pictures saved and uploaded under the right names: a pasted screenshot goes up as image.png, a second different picture of the same name is copied as \"name (2)\" and the document says so, a new upload configuration starts enabled", IU04);
            await Case("IU05 pictures embedded in the document (base64): a pasted screenshot as a PNG or, chosen, a JPEG; an inserted picture file with its own bytes; its right-click menu saves it into the image folder and embeds it again", IU05);
            await Case("IU06 a picture kept in the document is not shown as its base64 in the visual editor: switched from source mode with the caret below it, and the caret moved up onto it", IU06);
            await Case("IU07 image upload to S3 through a connection saved in Settings > Cloud storage (MinIO on the test machine): a pasted screenshot and an inserted file are in the bucket as image/png with their bytes, the links are the public URL and the key, the secret is not in the upload's configuration", IU07);
            await Case("IU08 image upload to WebDAV through a saved connection (WsgiDAV on the test machine): refused and said without a public URL and with a wrong password; then the picture is in the folder (made, ${year} expanded) with its bytes and the link is the public URL, the folder and the name", IU08);
            await Case("IU09 an older S3 upload configuration moved to a saved connection: endpoint, keys and addressing in a connection with the secret in the locker, the old fields kept, an incomplete one left, no second connection when moved again, the upload goes through it", IU09);
            await Case("IU10 the upload settings' cloud storage picker: Add cloud storage… goes to Settings > Cloud storage and back with the connection added chosen; folder and public URL saved; S3 on a connection hides the endpoint and keys, its own fields bring them back", IU10);
            await Case("PR34 Settings > Cloud storage, Test connection against a server that takes the connection and never answers TLS: Stop shown, the window answers meanwhile, \"no answer from host:port\" within the limit; Stop ends a second test at once", PR34);
            await Case("PR35 with a connection whose folder is missing and one whose server never answers saved, the window answers within 2 s throughout: saving them, Create folder, the File menu, File > Export, the phone icon and Settings again and again; the UI watchdog logs no block", PR35);
            await Case("PR36 the UI watchdog: the window thread kept busy 3.5 s is logged as blocked, naming the last line before it, and as answering again", PR36);
            await Case("PR41 Settings > Cloud storage with the credential locker hanging, the real mouse: Test then Cancel says not saved and keeps nothing; Save closes the dialog, the page confirms and lists it, the files hold it (the password sealed), the log has Save's steps; a save slower than its limit says so and the dialog stays, then Save works", PR41);
            await Case("PR42 the credential locker hanging: a connection whose password is only there is listed as needing it, Edit and Save keep it; Send to phone through it (Save and use, a stand-in phone by QR code, a document sent and received); a new relay inbox; the window answers throughout", PR42);
            await Case("PR43 Send to phone with no phone added: the status bar's icon (real mouse) opens Phone reading's dialog within 2 s, saying the document goes once one is added, Add phone usable within 2 s more, nothing sent; with the credential locker hanging the dialog says why within 6.5 s and Start over then shows a QR code; the same from File > Export > Phone reading… (loading said first); healthy, Add phone usable within 2 s", PR43);
            await Case("PR44 the 1.4.5.9 check's findings: with the state file gone and the keys kept, the status bar's icon sends to the inbox's phone (no \"no phone added yet\"); the dialog's list and \"Loading…\" never at once, and closing it logs no aborted reads; with the cloud storage it sent through removed, the dialog names the storage removed and Change… chooses another", PR44);
            await Case("PR45 the relay's limits on the PC: the Phone reading dialog says the relay's allowance (per document, days kept); a document over the limit has its pictures packed smaller and is sent - the stand-in phone downloads and opens it, within the limit, its pictures as JPEGs, its text and formula as they were; one that cannot fit is not sent and the message says its size and the limit; with the interface in German, Chinese and Japanese the allowance's end and the phone's last look are written in that language's way (01.06.2030, 2030/6/1, 2030/06/01), not the Windows region's", PR45);
            await Case("PR46 phones' names from their device records (staging relay): a phone without one shows as Phone XXXX, by its name once it uploads one (fetched when its SHA-256 changes, not again otherwise), one that joins with its record by its name at once; Remove says the name", PR46);
            await Case("PR47 Send to chosen phones… (staging relay): two phones listed by name, one ticked off - the notice says to whom, the relay lists it to the chosen phone only; Send to phone after it reaches both and replaces the one-phone version", PR47);
            await Case("PR48 a chosen phone removed behind this PC's back (staging relay, 409 unknown_recipients): the phones listed again, it dropped, the rest sent to and the notice says so; the only one chosen gone: nothing sent, the message names it", PR48);
            await Case("PR49 own storage (WsgiDAV, stand-in phone): the smaller QR code TLP2:L: when switched on (remembered, enlarges) read by the stand-in, the JSON form when off; a phone whose record lacks \"to\": no choice and the dialog names it; once it says \"to\", sent to one phone: its marker has \"to\", only that phone takes it", PR49);
            await Case("PR50 own storage (WsgiDAV, stand-in phone): a document acknowledged and nothing more sent - opening Phone reading (File > Export, real clicks) cleans up its content, marker and ack on the server", PR50);
            await Case("PR51 own storage: a phone that finished pairing after Phone reading stopped watching - Send to phone from the status bar looks once, finds it and sends (no \"No phone added yet\"), the stand-in phone receives it", PR51);
            await Case("PR54 a phone removed in Phone reading's dialog and paired again at once by the QR code the same dialog shows (staging relay and own storage WsgiDAV, the stand-in with the same device id): the dialog says it is added by its name, the notice too, it is listed within seconds; it stays (reopened; own storage: its record is not removed again) and a document sent reaches it", PR54);
            await Case("MC02 Send to phone through MCP and typedownctl (staging relay, two stand-in phones): the phones listed by name; a document sent by id to all, a file by path to one phone by name - the relay lists each to the phones it is for, the window names the client; switch off, not agreed, an unknown phone and a path that is not a document are refused and nothing is uploaded", MC02);
            await Case("PR55 Start over on the relay (staging): the inbox left behind has its phones removed - the old phone is answered 401 there, the new inbox is a fresh one on the same relay, the log says so", PR55);
            await Case("PR57 relay registration codes and other PCs (staging relay, audit M1): the dialog closed, the code it showed is refused; a new code shown, the one before is refused; a device that joined as a PC is listed as an unknown computer, a notice says so, Remove (real click) takes it off and the relay cuts it off (401); a pairing code whose slot someone wrote first (audit L1) is replaced at once and said, a phone pairs with the new one, the fourth in a dialog is said as a failure", PR57);
            await Case("RT01 Add remote folder with the real mouse (root menu, dialog: connection, two folders entered, the name proposed, Add): rooted there, its level listed as the local tree lists (no hidden names, no pictures), a folder opened lists its level only (one request), kept and offered in the root menu and Settings", RT01);
            await Case("RT02 a remote tree is not polled; the refresh button lists the root again (added and removed files shown), F5 lists the open folders too and not the closed ones, Jianguoyun's limits never met", RT02);
            await Case("RT03 large remote folders: 1,205 WebDAV documents shown 1,000 and Show more; Loading only after a second, a folder closed while listed is called off; S3 pages of 1,000, a marker's empty folder and a prefix's folder", RT03);
            await Case("RT04 remote failures said where they are: a level that cannot be listed (retry), a server that does not answer (the last list and since when), busy, a refused password (requests stop, the editor, listed again); the window answers, no watchdog record", RT04);
            await Case("RT05 a remote document opened from the side bar, edited and saved with Ctrl+S twice (the second while the first goes up): the remote badge and ↑ in the tab, uploading then Saved to … in the status bar, the server has exactly the editor's text; its picture beside it; known by its remote path (tab tip, recent files)", RT05);
            await Case("RT06 changed on the server meanwhile: Ctrl+S asks (the conflict dialog); Keep mine puts mine on the server and keeps theirs as a copy; Reload puts theirs in the editor, keeps mine as a copy, Ctrl+Z brings it back", RT06);
            await Case("RT07 changed on the server, nothing changed here: shown again, the editor has the newer text by itself and nothing is written to the server", RT07);
            await Case("RT08 auto-save of a remote document: uploaded 3 s after the typing, the next one no sooner than 30 s after it, Ctrl+S at once", RT08);
            await Case("RT09 the server does not answer: Ctrl+S saves here at once, the window answers, the status bar says it waits and the tab shows !; the server back, a click on the status bar sends it", RT09);
            await Case("RT10 saved here without a server and the app ended: started again without the server the edited text is back from the working copy; the server back, the upload left over goes up by itself", RT10);
            await Case("RT11 an S3 document (MinIO, reliable): opened from the side bar, saved twice, the bucket has the editor's text; another client's change is a conflict, Keep mine; a prefix-only folder's document saves too", RT11);
            await Case("RT12 S3 without ETags (proxy): compare before writing; a change by another client still a conflict (Reload); a full bucket said and waits, retried by the reader", RT12);
            await Case("RT13 a remote folder's menu: New file twice (Untitled.md, then Untitled (2).md, the first not replaced) and New folder, on the server and in the tree", RT13);
            await Case("RT14 rename in the remote tree: the server has the new name and the same content; onto a name that is there it is refused and nothing changes; an open document's tab follows and its next save goes to the new name", RT14);
            await Case("RT15 delete in the remote tree: asked first (Cancel deletes nothing), then gone from the server and the tree, an open document's cached copy kept; a folder deleted with what is in it", RT15);
            await Case("RT16 drags: a remote file onto a folder of its location moves there; a file of this PC onto a remote folder uploads a copy, and again asks (Keep both)", RT16);
            await Case("RT17 File > Save as Remote: a local document saved into a remote folder through the dialog; the tab is that remote document from then on", RT17);
            await Case("RT18 offline after a restart: the side bar on its remote folder again, the last list shown and said as of when; a cached document opens; the server back, the note lists again", RT18);
            await Case("RT19 a remote document's tab closed while its upload goes on and the server refuses it: the notifications say so with Open, which brings it back with its text", RT19);
            await Case("RT20 quitting with an upload going on: the window goes at once, the process waits at most 5 s, the server has the text", RT20);
            await Case("RT21 search on a remote folder: a name four levels down in folders never opened and a folder by its name found, each folder listed once (no Depth: infinity); a result opens the remote document", RT21);
            await Case("RT22 remote content search: the downloaded copies only at first (said so, nothing downloaded); the whole folder when asked (the rest downloaded and found); again, nothing downloaded twice", RT22);
            await Case("RT23 remote search stopped: Stop ends the walk and nothing is asked after it; a busy server (503) stops it and it is said; the window answers", RT23);
            await Case("RT24 the pointer resting on a remote folder or file shows no F5 tooltip (the user's list, 71); F5 still lists the root again", RT24);
            await Case("RT25 how remote folders and documents are marked: the accent badge on the root button and a remote tab (its title without ☁) beside a local one, the root menu, in the light and the dark theme, pictured (the user's list, 73)", RT25);
            await Case("RT26 adding network storage as a new user (the user's list, 72): no connection - only New connection…; the editor tested and saved comes back with it chosen; a folder clicked into, Add, the side bar on it; a refused password offers Edit connection…; a server that cannot be written to turns Add into Add read-only; every step pictured", RT26);
            await Case("RT27 a remote file dragged and let go over another remote file or a folder opens nothing (the user's list, 74); the server as it was, the move made; a click afterwards opens; the rows on screen say what the tree has; a remote folder dragged onto another moves into it", RT27);
            await Case("RT28 a remote folder dragged from one folder to another and back three times (the user's 88): on the server and in the tree it is where it was let go each time, with its file; the folder let go on is not left lit; let go on its own folder nothing is sent; the log says where a MOVE went", RT28);
            await Case("RT29 New folder and New file at a remote root (the user, a reader's PC: Jianguoyun said made for a folder there, a new file unseen among 60): \"New Folder (2)\" made beside the one there, and each new row is in view with its name being typed", RT29);
            await Case("IN01 several image files dropped at once: each in a paragraph of its own, in the drop's order, one undo step", IN01);
            await Case("VI01 Vim keys in source mode: real keys edit (dd, A, Esc), Ctrl+V reaches Vim as block visual, u undoes, :w saves", VI01);
            await Case("VI02 Vim keys in reading mode: G, gg, ]] and Ctrl+D move the page", VI02);
            await Case("TC01 a tab closed with its x button: the outline shows the headings of the tab shown next", TC01);
            await Case("TC02 a tab closed while its neighbour is not the tab used last: the outline is the shown tab's, with long documents", TC02);
            await Case("TC03 a long document's tab closed and another file opened right after: the file opened is the one shown", TC03);
            await Case("TM01 a tab's menu: Close Tabs to the Right on the second of four leaves the first two, the second shown; Close Others on the first leaves it alone, shown; a file's tab offers Copy as Path, Open File Location and Show in Side Bar", TM01);
            await Case("TM02 a tab's Show in Side Bar with the tree scrolled to its top: the last of eighty files, then the last of sixty two folders down, each brought into view and selected in the tree, the folders down to it opened, the root where it was", TM02);
            await Case("XM01 the editor's context menu after a real right-click on a paragraph, a link (its address copied), a code block, a display formula and a table cell, in source mode and in reading mode, and on an Open Recent entry: the items each place has and the ones it must not", XM01);
            await Case("XM02 File > Open Recent, an entry's menu, Remove from list with a real right-click and click, twice in a row: each time the entry right-clicked is gone and the others stay; Delete takes out the entry highlighted with the mouse or the keys", XM02);
            await Case("XM03 Open Recent's entry menu has the menus' background in the app's light, dark and black themes, the system's, and dark with a custom theme", XM03);
            await Case("SA02 Save As onto a file open in another tab is refused with a dialog: that file keeps its text, the document saved keeps its path, the file is open once", SA02);
            await Case("SA03 a document not saved yet is offered under its first level-one heading in the save picker; with none, untitled", SA03);
            await Case("MU01 several cursors in source mode: Ctrl+click adds one, Alt+drag a column, Ctrl+D the next same word; typing goes into each; Esc leaves one; one undo takes the edit back; Alt+Up/Down moves the line, Shift+Alt+Down copies it", MU01);
            await Case("MV01 Ctrl+D in the visual editor with real keys: the word at the caret selected, twice more the next same word added (the bold one too), Ctrl+Shift+D lets the last go and takes the next; a word typed goes into each, the bold one still bold; Esc; one Ctrl+Z takes it back from all", MV01);
            await Case("MV02 Alt+Up/Down in the visual editor with real keys: the paragraph moved above the list, the caret kept (Z typed there), one Ctrl+Z each for the Z and the move; a list item moved with its nested item, not out of its list; Shift+Alt+Down copies a paragraph, one Ctrl+Z takes it back", MV02);
            await Case("FI01 the find bar's In selection only with real keys, in the visual editor and in source mode: Ctrl+H on a selection of several blocks opens the bar with it on; the bar counts the matches inside only; Replace all (Ctrl+Alt+Enter) replaces inside only and one Ctrl+Z takes it back; the bar opened on no selection has it off and counts every match", FI01);
            await Case("TD01 a tab dragged past the last with a real mouse and let go looks as the other tab not shown does, and as it did before the drag; the tab shown dragged to the start still looks as the tab shown, the others as they did; dragged again at once it moves; a new tab after goes beside the others with the + after it", TD01);
            await Case("TD02 a tab dragged out of the strip and let go over the document, the status bar or the title bar opens no dialog and keeps the tabs", TD02);
            await Case("TD03 tabs put in close together (eight files opened one after another, as a session is put back) have their looks set fewer times than tabs put in, not twice for each; no tab's states logged while they are as set", TD03);
            await Case("OQ01 files asked to be opened at the same moment all open, each in a tab of its own with its own text - not every one but the last dropped", OQ01);
            await Case("DB01 a <details> block (Typedown issue #1): the issue's example one block, closed, its summary shown; opened by a real click on its toggle and closed by one on its summary, the document left saved; saved, the file as it was; the setting on in Settings > Editor", DB01);
            await Case("DB02 a <details> block made and edited as a person does: Paragraph > Details block wraps the paragraph, the caret in its empty summary, the item checked; Enter into the block; a real double click edits the summary; saved as typed", DB02);
            await Case("FE01 a file's Open File Location and Copy as Path the same from its tab, its folder tree row, its Open Recent entry and its home page entry, clicked with a real mouse; a recent file that is gone shows its folder", FE01);
            await Case("MM01 a long document with formulas and footnotes switched between visual and source mode 70 times, then two documents swapped 40 times: once the web view has given back its caches (garbage collected, a critical memory pressure, the memory target low), the private memory of the host and its WebView2 grows by less than 80 MB from the 30th switch to the 70th, and from the 10th swap to the 40th", MM01);
            await Case("MM02 Release memory when minimized: off, a minimized window keeps the normal memory target; on, its web view gets the low one while minimized and the normal one once restored, its document still shown", MM02);
            await Case("BM01 \\( \\) and \\[ \\] as formula delimiters: off, only $ and $$ are formulas; turned on with the document shown, \\( \\) and \\[ \\] are drawn as formulas, the host's text is the file's; one typed with real keys is a formula and is saved as typed, the \\[ \\] block as written", BM01);
            await Case("SX01 Settings > Editor > Superscript and subscript: off (the default), ^2^ and ~2~ are text; turned on with the switch, raised and lowered in the editor and an HTML export, ~~text~~ still strikethrough; turned off with the document shown, text again at once; the host's text is the file's", SX01);
            await Case("DE01 Settings > General > Default Markdown editor: the button opens Windows' Default apps settings (SystemSettings started); closed again at the end", DE01);
            await Case("NC01 File > New from Clipboard: Alt+Shift+N pressed with real keys makes a new tab, shown, with the clipboard's text, in reading mode too; with no text on the clipboard it says so and makes none", NC01);
            await Case("NC02 New from Clipboard from another program: off (the default) the key pressed with the window minimized does nothing to it; on, the window comes back in front with the clipboard's text in a new tab", NC02);
            await Case("UP01 Settings > About > Check for updates against a given feed: a newer release said with its page, an older one up to date, a site's feed (version, url, pages by language) read and its page opened, this build's three numbers up to date, a feed without a version a failure; the daily check's box turns it on, a newer release then leaves a card that Later takes away, and off none", UP01);
            await Case("SE01 the startup action chosen on the settings page is in the settings file, and so are the two home page switches below it", SE01);
            await Case("MF01 Settings > General > Markdown file icon, under a registry root of the case's own: installed, the app's icon, a .png made into an icon file of six sizes in the data folder and the Markdown icon each written as the user's DefaultIcon (the last by taking the override away); a text file picked is refused with a dialog; the custom file deleted, the start's check goes back to the Markdown icon; portable, Register writes the file type (the shipped icon, this exe's open command, Open with of the nine Markdown extensions) and Remove from Windows takes all of it away; the Store's package does not offer it", MF01);
            await Case("RC01 two folders opened, A then B: File > Open recent > Folders lists B then A by name and folder, and choosing A makes it the folder pane's root", RC01);
            await Case("RC02 a recent file deleted stays in the list greyed out and its menu's Remove from list removes it; Clear recent files leaves the recent folders", RC02);
            await Case("RC03 with \"Remember recently opened files\" off a file opened is not listed; Clear recent on the settings page empties files and folders", RC03);
            await Case("FN01 the folder pane's up arrow, the folder above chosen in its root menu and \"Set as root\" on a folder each move the tree; the open documents stay as they were", FN01);
            await Case("FT02 a folder in the file tree is shown as a folder that expands after the root changed: up from a folder of files to a folder of folders, and back and forth", FT02);
            await Case("FT03 the same after a big folder was expanded and the root changed, a folder moved in, one renamed from a temporary name and one whose attributes changed", FT03);
            await Case("FT04 a file opened in Repo/docs (the tree following it there) and the root set at once two levels up: Repo expanded shows docs as a folder", FT04);
            await Case("FT05 a file of the tree dragged onto a folder of the tree with the real mouse moves into it, and the drag opens nothing", FT05);
            await Case("FT06 the pointer resting on a folder or a file of a local tree shows no F5 tooltip (the user's list, 71)", FT06);
            await Case("FT07 a file of the tree dragged with the real mouse and let go over another file, below the rows or over a folder opens nothing (the user's list, 74); a folder's click opens and closes it; a folder dragged onto a folder moves into it, not into itself or one inside it; a click still opens in the current tab, a double click in a new one", FT07);
            await Case("FT08 a file of the tree dragged onto a folder holding one of its name (B11, a store review): Windows' question comes in front, the window answers while it is open; closed, nothing moved or replaced and the window usable", FT08);
            await Case("FT09 a folder of the tree dragged with the real mouse onto another folder and back (the user's 88): it moves there with its file each time, and the folder let go on is not left lit", FT09);
            await Case("FT20 the buttons beside the folder's name make a file and a folder in the folder shown (87); scrolled to the end, free space under the last row gives the folder's menu", FT20);
            await Case("FQ01 the side pane's folder search typed with real keys: file and folder names in the first group, contents below, each counted; five names and a show-all row; a file matching both listed once with its marker; big, hidden, dot-folder and node_modules entries left out; each group folds and opens; a folder result opens it in the tree with the root kept, a content result opens the file", FQ01);
            await Case("FQ02 a folder opened in the side pane and a document opened from beside it: the search finds names in the folder and the file next to the document, led by its folder's name", FQ02);
            await Case("FR01 the find bar's results list (\"Search in document\"): with the Outline in the side pane, Ctrl+F and a word typed with real keys, the bar says 1 of 6; \"Show all results\" lists the count and six entries, each its place and the line around its match; entry 3 clicked with the mouse selects exactly the third match in the editor and the bar says 3 of 6; closing the list shows the Outline again; with the side pane closed the list opens it and closing the list closes it again; closing the find bar closes the list too", FR01);
            await Case("FN02 with a folder opened, the button beside the root's name moves the tree to the folder of a document outside it", FN02);
            await Case("FN03 an open document deleted from the folder pane's menu: its file to the Recycle Bin, its row out of the tree; a file not open the same; the folder's other file left", FN03);
            await Case("FW01 an open document renamed outside the app is followed by its window, also after the app renamed it once", FW01);
            await Case("FV02 a favourite file double-clicked opens in a tab of its own, the document shown before kept; its menu offers Open and Open in new window", FV02);
            await Case("FV01 a file favoured from its tab's menu and a folder from the tree's menu are in favorites.json and the folder pane's group, still after a restart (and on the home page); renamed in the tree, the favourite follows", FV01);
            await Case("HP01 a start with the settings as they come shows the home page; a recent file clicked there opens in its tab and the home page goes", HP01);
            await Case("HP02 Ctrl+N and the + button show no home page and the next letter goes into the new document; with \"New tabs show the home page\" on, Ctrl+N shows it", HP02);
            await Case("HP03 the last tab closed leaves the window with the home page (closed again, the window goes); a session whose files are gone shows it; with the switch off a blank document", HP03);
            await Case("SR02 a window with an unsaved document behind the one shown, closed with automatic saving on: the session names the tab the reader was on as the active one, not the last one saved", SR02);
            await Case("SR03 Keep unsaved changes when closing on, two untitled documents unsaved among the tabs: closed and started again, the start shows the tab closed on (a file, then the second untitled one, its text with it), the tabs in their order", SR03);
            await Case("SR04 started with a file (a double-click in Explorer) when the start brings the session back: the tabs open before are back, the opened one rightmost and shown first; started with a file the session has, not twice; the start a new file, the opened one alone", SR04);
            await Case("SR05 the session written while the window is open (audit 2026-12-23 P13): two files opened and the save timer's tick, the process killed, the start brings both back; a third opened and Windows signing out at once (WM_QUERYENDSESSION, WM_ENDSESSION), killed, the start brings the three back", SR05);
            await Case("SR01 a cold start bringing the last session back: the active document on screen within seconds of the window, the other tabs not waited for", SR01);
            await Case("JT01 switching between long documents the text in the window stays still - no block moving by half a pixel or more from frame to frame, while drawn or after", JT01);
            await Case("JT02 back to a long document from a short one - read a quarter, 60% and 95% of the way down, and left while still drawn - the screen goes from the cover to it without the short one again, and its text stays still frame by frame; predicting the layout off and on, in visual and in reading mode", JT02);
            await Case("JT03 back to a long document read far down: while the blocks above are drawn back and the reader turns the wheel, the frames come at most 50 ms apart in the middle and a notch reaches the next frame within 100 ms", JT03);
            await Case("JT04 back to a long document left at its very end, after 3 s, 60 s, or 90 s with the window minimized, nothing touched: the block in the window stays there for 15 s; or the wheel turned up: the page goes up a few blocks a notch, no further; predicting the layout on and off, at the reader's window and settings", JT04);
            await Case("WD01 the window comes back where it was after the process ends, closed or killed, and another window opens set off from it", WD01);
            await Case("LT01 a long document opened: its text on screen within 1.5 s, drawn whole within 10 s, the page never more than 200 ms without a frame meanwhile, and Ctrl+End or a search right after opening shows the end within 1 s", LT01);
            await Case("HJ03 the outline's jump to a heading far down lands and stays there - while a long document is still drawn and once it is", HJ03);
            await Case("HP04 with files open, File > Home, the home button and Ctrl+Shift+H show the home page in one blank tab, the documents left alone; an automation write into it hides it with the text written", HP04);
            await Case("HP05 the home page hidden by typing, and by its New document button, leaves the keys in the editor", HP05);
            await Case("HP06 the home page's recent files show their time whole at every window width", HP06);
            await Case("WP02 pasted web pictures: one behind hotlink protection is fetched with the page as referrer, a page that is not a picture is kept on the web and said, and an untitled document saved into a folder takes its pictures along", WP02);
            await Case("EX02 an export says where it was written, with buttons to open it, and goes when closed; with no action after export, nothing shows", EX02);
            await Case("TB01 the table toolbar's Resize table opens with the table's own size; Cancel leaves the table as it was; OK resizes it", TB01);
            await Case("TB02 a 400-row table: typing after a real click goes into the cell, 20 arrow keys cost the host under 40 ms of CPU each, Shift+Left x5 is counted in the status bar and replaced by typing, the Paragraph menu's Table checked (the review's P1)", TB02);
            await Case("TH01 a custom theme colours the page in visual, reading and source mode, and a change shows at once in each", TH01);
            await Case("RD01 reading mode: the context menu offers copying and selecting only, Copy works on a selection, copy as plain text leaves the Markdown out, Ctrl+Z changes nothing", RD01);
            await Case("RD02 reading mode: Focus mode and Typewriter mode in the View menu are disabled and drawn fainter than the entries that work, in Dark and Light, whether the menu was opened before or not", RD02);
            await Case("DG02 every diagram of the showcase document, written into a window just opened, is drawn once", DG02);
            await Case("PL01 Settings > Editor > Draw Mermaid diagrams with: Pele chosen draws a flowchart and an agentflow (which Mermaid cannot), Mermaid chosen again draws the flowchart with Mermaid", PL01);
            await Case("PL02 Settings > Editor > Draw Mermaid diagrams with, chosen in its list on the page: Pele and then Mermaid again, the app lives on and the setting follows", PL02);
            await Case("SV01 every switch and list of the settings pages is inside a narrow window, in English, German, French, Japanese, Chinese (Simplified and Traditional), Russian, Polish and Turkish", SV01);
            await Case("SC01 every list of the settings pages, each of its choices made in it as a person makes it: the app lives on and the list shows the choice", SC01);
            await Case("SN01 moving about the settings never leaves them by itself: Help > Shortcuts, General in the pane, its Shortcuts row shows the shortcuts; Ctrl+, leaves them from any section", SN01);
            await Case("SL01 a click low on a settings section stays where it is: scrolled to the bottom of Editor and of General with the wheel, a setting's title and a switch clicked, the page does not scroll back up and the focus is not taken to the first setting", SL01);
            await Case("DG03 a diagram's copy button, with the real mouse in the dark theme: shown on hover; a click puts a picture (mostly white, light theme) and the fenced Markdown on the clipboard, and leaves the document as it was", DG03);
            await Case("CB01 a display formula's copy button, with the real mouse in the dark theme: shown on hover, none on an inline formula; a click puts a picture (black on white), RTF with it and the formula's $$ Markdown and its MathML as Word writes it on the clipboard, no HTML; the document as it was; Word pastes an equation it can edit; pasted back it is the formula", CB01);
            await Case("CT01 Copy Table As > Plain Text / CSV / TSV with the real mouse, in the visual editor, reading mode and source mode: the clipboard holds the table as text only (links and code as their text, an escaped pipe a pipe, a <br> a line break or a space, CSV quoted with CRLF); a selection from one cell to another copies those cells (\"Copy Selected Cells As\"); not on a paragraph; the document unchanged", CT01);
            await Case("CT02 cells selected by a real drag, then a real right-click on one of them (the user's 69 follow-up): still highlighted while the menu is open and after, Copy Selected Cells As copies those four cells, again the same; right-clicked outside them, the whole table", CT02);
            await Case("CB02 a table's copy button and the menu's Copy table, with the real mouse: the button above the table's top right corner; the clipboard holds the table as HTML (header row, alignment, formatting) and its Markdown as written; the document as it was; Word pastes one 3x3 table; pasted back it is the table's Markdown", CB02);
            await Case("CB03 Ctrl+C while another program holds the clipboard open (OpenClipboard fails, 0x800401D0): held longer than a moment, no error dialog is shown; let go, the copy lands in the background and nothing is asked", CB03);
            await Case("CB04 the clipboard held past the whole retry of five seconds: the copy is given up on and said in the window's card, no dialog; let go afterwards, nothing lands and the document is as it was", CB04);
            await Case("IM01 the showcase's checkerboard, after View > Source mode and back, is drawn and not failed when clicked", IM01);
            await Case("IM03 a picture resized by dragging the handle at its lower right corner with the real mouse (B22): the handle shows on the clicked picture, the document says style=\"zoom:N%;\" with N the width drawn over its own, in proportion; one Ctrl+Z gives the document back", IM03);
            await Case("MS01 a caret clicked into the middle of a long document, after View > Source mode and back, is on the same line and at the same height in the window", MS01);
            await Case("CP01 Copy pasted into Word: pictures at absolute file:/// addresses, a name and an alt text with brackets, an SVG sized in pt, a JPEG", CP01);
            await Case("TH03 the side pane marks what is chosen (the bar under Files/Outline, the outline's and the folder tree's row pill) in a custom theme's accent, and in the system accent again without one", TH03);
            await Case("ES01 an editor shortcut only the app carries out (Ctrl+1, Heading 1) works while one types in the editor", ES01);
            await Case("ES02 Ctrl+B on a selection makes it bold, and it stays bold a while later", ES02);
            await Case("TI01 the window carries the app's icon (Alt+Tab, taskbar, system menu)", TI01);
            await Case("TE01 the restored window resizes from its top edge and top corners", TE01);
            await Case("MN01 a minimized window's document is written and saved through the automation API", MN01);
            await Case("LK01 a link to another Markdown file opens it as a tab of the same window when files open in tabs", LK01);
            await Case("LK02 a link to a local file - relative and percent-encoded, a drive's path, file:///, a reference link - goes to Windows as its absolute path: Ctrl+click in the visual editor (a plain click places the caret), a click in reading mode", LK02);
            await Case("LK03 a link to a missing file says so; a link to a program or a script asks first (Cancel runs nothing, Open hands it over); a link to a folder opens it", LK03);
            await Case("LK04 a web link opens at once; a link of another kind (tel:) shows its whole address and asks first (Cancel hands nothing over, Open hands it over); a link the page asks for with no click or key before it is asked about too", LK04);
            await Case("LK05 a link to another computer is not looked for before the question: it asks (Cancel the default), Cancel hands nothing over, Open hands the path over (audit review 2026-12-23, 2.1)", LK05);
            await Case("FL01 the settings' font family box suggests the installed fonts", FL01);
            await Case("FL02 the font picker beside Settings > Editor > Font: every installed font listed without typing, narrowed by its box; the one clicked goes first in the setting, the fallbacks after it kept", FL02);
            await Case("FO01 after another window and back, and after the context menu closed with Esc, the next letter goes into the document", FO01);
            await Case("TH04 Windows switched between light and dark while the app follows the system: caption buttons readable, editor follows", TH04);
            await Case("FT01 the file tree sorts names as 1.3.7 did", FT01);
            await Case("MN02 a window minimized a while and restored: a document opened at once is shown within 5 s and takes keys", MN02);
            await Case("TH05 the editor follows Dark, Black, Mica off and on, then Light (it stayed dark under a light window)", TH05);
            await Case("TH06 a custom theme switched back to Light or Dark: the editor page, the line beside the side pane, the side pane and the status bar are drawn as before, and the editor is dark under Dark", TH06);
            await Case("TH07 the settings' and the dialogs' controls (a switch, the accent button, a check box) take a custom theme's accent, with readable text on it, and the system accent again without one", TH07);
            await Case("SB01 the status bar switches modes: its reading button and badge go into reading mode and back to the mode it was entered from (source too), and its mode menu ticks the mode and greys focus and typewriter mode where they do nothing", SB01);
            await Case("SB02 a click on the status bar's count shows the document's numbers on its visible text (words, CJK characters, headings, links, pictures, reading time), and the count it shows can be chosen there", SB02);
            await Case("CW01 windows opened and closed at once, twenty times, the closes before and between the work queued for them: the app keeps running; the work that threw is named", CW01);
            await Case("DK01 the dark theme's surfaces are dark: the editor with a code block scrolling sideways, the side pane's outline and files, the editor's menu, the settings page, each a picture with few light pixels", DK01);
            await Case("KR01 a window closed lets go of its document's folder: renamed and deleted from outside after the close", KR01);
            await Case("PD01 File > Export > PDF in the app writes a PDF with the document's headings as its bookmarks and its picture in it", PD01);
            await Case("SA01 a save whose page does not hand over its text in time writes nothing: Ctrl+S says it failed, auto-save says why in the status bar, the file as it was; answered again, it saves", SA01);
            await Case("AS01 a file with a crash backup opened while auto-save is on, the restore question left up past two turns of the save timer: the file on disk and its backup stay its own (the document shown before is not written into it), Delete shows the file, Restore the backup, which auto-save then writes into its own file", AS01);
            await Case("TS01 ISO timestamps (2026-12-07T10:30:00Z, without a zone, with +08:00) pasted twice and typed after, copied, cut and pasted back with real keys, saved, and written alone by a client: the clipboard, the host's text, the file and the client's read hold them as written", TS01);
            await Case("XP01 the page cannot name a file for the host to write: an export answer with a path, with no ticket, a made-up one or one answered already writes nothing and shows nothing; a print nobody asked for is refused; exports the host asks for are written; a permission the page's script asks for (location) is denied without a prompt and a download it starts is cancelled (audit 2026-12-23 L12)", XP01);
            await Case("XS01 script in a document's raw HTML (ruby, img, svg, details, iframe, a javascript: link) does not run when it is opened, read or switched through source mode, nor in pasted web content (a link whose text is its address, markup with handlers); the page's policy stops a handler put straight into it; ruby, kbd and sub still draw", XS01);
            await Case("IR01 an inline SVG's gradient and clip path and a <label for> in a document's raw HTML work in the editor (editing and reading: the gradient's colour on screen, the clip by hit testing, the label's control) and in the HTML export, which keeps the ids as written; the export's policy also forbids <base>, form submission and plugins (audit review 2026-12-23 4.2, 4.3)", IR01);
            await Case("SB03 the status bar shows whether the document is saved, and when auto-save holds a file back (one it could not read without loss) it says so and why", SB03);
            await Case("SB04 a selection shows its count of the whole in the status bar, and the whole count again once it is gone", SB04);
            await Case("SB05 the status bar shows the file's encoding and line ending: CRLF chosen there is what a save writes, and a GBK file is read again as GB18030 from its menu", SB05);
            await Case("SB06 the status bar names the heading the caret is under, and a click on it opens the outline", SB06);
            await Case("SB07 a narrow window puts the status bar items with no room into a \"...\" menu (the heading first, the count stays), and a right-click chooses which items show", SB07);
            await Case("SB08 a save by hand of a file whose encoding could not be read exactly asks first: Cancel (the default) leaves its bytes, Save as UTF-8 writes the text as shown; the API's save refuses with the reason, and the status bar marks the file", SB08);
            await Case("SB10 a tab switched away and back keeps a line ending change not saved yet and the encoding chosen with Reopen with encoding; the save writes them (audit 2026-12-23 M9)", SB10);
            await Case("SB11 a save waiting on the disk while an untitled tab comes in writes nothing, not the file in that tab's line endings; back on its tab the save writes the file's own LF (audit review 2026-12-23, 5.1)", SB11);
            await Case("SB09 the status bar's save state says when the file was last saved (its date on disk, the time in the tip; the time now after a save from the bar) and has the zoom: + and - a step, a click on the percent back to 100%; both chosen by a right-click", SB09);
            await Case("AC01 an edition hears of what happens around the writing: a document shown, the mode changed, an undo, the window left and come back to, a save under a new name and a rename, the page scrolled (not at every scroll event)", AC01);
            await Case("KY01 Ctrl+Z and Ctrl+Y are the host's undo and redo however close Ctrl and the letter come, in the visual editor and in source mode", KY01);
            await Case("UN01 a paragraph typed, selected and Enter pressed over it: one Ctrl+Z gives the paragraph back whole, a second takes the typing away, Ctrl+Y goes forward through both, in the visual editor and in source mode", UN01);
            await Case("UN03 Hide Done Items on, a long document of struck notes: Ctrl+Z and Ctrl+Y with real keys move nothing on the screen when the note undone is there, and take the page to it in one step when it is not", UN03);
            await Case("PR28 Send to phone: a tab's menu offers it; the Phone reading dialog links the phone app's page (typeleaf.uk/phone, with its QR code) while no phone is added and not once one is; closed by its guide link no watcher is left; a send from another tab's menu or from the folder tree leaves the reader on their document", PR28);
            await Case("PR29 Send to phone asks before the relay is used (Not now: nothing opens, nothing watches; Turn on: the dialog), and Settings > Export > Send to phone off takes away its entries (the tab menu's, the status bar icon) until it is on again", PR29);
            await Case("PR40 File > Export > Send to phone clicked while Windows' credential locker does not answer: the window keeps answering Windows throughout and the send ends in a message (1.4.5 hung until Windows closed it)", PR40);
            await Case("PR30 Send to phone through own WebDAV (the test machine, a stand-in phone on the reference implementation): set up in the dialog (a wrong password told by Test connection, other credentials for the phones), the locked QR code read by the phone, listed by name; a document on the server, read and checked by the reference, acknowledged and deleted at the next send; a newer version replaces one unread; a phone by the 8-letter code added and removed", PR30);
            await Case("PR31 Send to phone through own S3 (MinIO on the test machine, path style): a phone by the 8-letter code, a document read by the reference and deleted after its ack; Start over (asked twice) empties the prefix and the old phone is told", PR31);
            await Case("PR33 Own storage asked gently (the test machine's WebDAV through a proxy that counts and can refuse): a phone looked for every 5 s while the QR code is up; told 503 with Retry-After the dialog says so, takes the code down, and nothing is asked again before that time, even when the QR code is asked for again", PR33);
            await Case("PR32 The Phone reading dialog's states in screenshots, English and Chinese, at 1280x800 and 960x640: the relay (first use, QR code, pairing code, phones, removed) and own storage (storage dialog, test failed and ok, passphrase, QR code, pairing code, phones, start over asked)", PR32);
            await Case("UN02 undo steps by the kind of edit, within the pause: a long paragraph typed fast is several steps; after typing, one Ctrl+Z takes back alone Ctrl+B, a paste, a letter after Home, Backspaces, an automation write", UN02);
            await Case("KB01 shortcuts given other keys: Last used tab and Zoom in answer theirs and Alt+0 nothing; indent's picker warns, takes F4 alone, the page indents on it; Restore default gives Tab back", KB01);
            await Case("KB02 a shortcut changed in Settings applies to a window open already: File > New's new key opens a tab there and the old one nothing; put back, the old key again", KB02);
            await Case("ML01 the File menu clicked with the app in front and with Notepad in front: how long until the menu is on screen (the user, 2026-12-04: a beat late when not in front) - a measurement", ML01);
            await Case("ED01 in the visual editor Ctrl+Shift+Right selects by words and Ctrl+Shift+Down to the end of the paragraph, Ctrl+Left/Right move without selecting, Ctrl+F opens the find bar, and the wheel scrolls the page", ED01);
            await Case("ED02 Shift+Enter and Alt+Enter in a table cell put a line break in that cell", ED02);
            await Case("ED03 a real click at the end of the text shown of ~~<u>x</u>~~, **<u>x</u>** and <u>**x**</u>, a real Enter: the line stays whole (its closing tag and marks with it) and the new line is empty, a letter typed goes there; Ctrl+Z gives the one line back", ED03);
            await Case("OL04 measured: switching to a document of 3000 headings, the host's time to build the outline's tree, hand it to the pane and have it laid out", OL04);
            await Case("OL05 Ctrl+Tab to a document of 3000 headings with the outline shown, letters typed straight after: every one reaches that document", OL05);
            await Case("OL06 a plain text document has no outline: from a .md to a .txt (a # line, a ```md block's heading in it) the outline empties, back to the .md it is its headings again; written into, the pane closed and opened, a .md with none", OL06);
            await Case("NF01 the notices: an export's card as it was (text, Open, Open file location, close), its line kept after the card is closed; the first edit's notice turned off makes a quiet line and no card; the status bar's bell has a dot while some are unread, lists them newest first with their buttons, reads them when opened, Clear all empties it", NF01);
            await Case("EL01 running as administrator (a start simulated as such): the window's notice says dragging does not work and what to do, its text by the reason (started so / the whole PC elevated), closable, kept in the notices list; the hand-over's facts and its steps to Explorer's ShellExecute probed on the real desktop (ShellExecute itself not called); Settings > General says automation and MCP are not available beside the switch, only when started as administrator (audit L11)", EL01);
            await Case("WE01 What's new after an update: the version last seen put back and the host restarted, a card names this release; See what's new opens the release's document in reading mode (typing changes nothing, another tab is in the reader's mode); the next start shows nothing; No thanks closes it and keeps the version; turned off in Settings > About (real click) an update shows nothing; About and Help > What's new open the document", WE01);
            await Case("SK01 the scratchpad: off, its key does nothing; on, View > Scratchpad shows a window of its own over the others; typed text kept when hidden and shown again (its key in it and in the main window, Esc); Put in Scratchpad adds the selection at the end; its pin lets it go behind; the text, the pin and its place kept over a restart", SK01);
            await Case("SK02 the scratchpad pinned over another program: its x clicked there leaves that program in front (the app is not brought forward); reached from the app, its x gives the app the keyboard back", SK02);
            await Case("SK03 Put in Scratchpad leaves the done items of a real selection out (ticked tasks, items and paragraphs struck whole, a done item's items with it), the scratchpad's real text checked; Ctrl+C keeps them; done items only: nothing put in; within one done item's text: put in", SK03);
            await Case("MK01 marks (the user's 54): Ctrl+F2 marks three blocks, a ribbon beside each; F2 and Shift+F2 put the caret on the next and previous, round the document, in view; the file untouched; a paragraph typed above moves them; kept over closing and reopening; changed outside, found by their text and the deleted one dropped; source and reading mode jump; Edit > Marks > Clear takes them all", MK01);
            await Case("MK03 Ctrl+F2 marks the caret's block in a long document with Hide Done Items on and an unclosed fence in a quotation in a list (the user, 2026-12-04): a clicked paragraph far down and a list item after the fence each get their own mark, the ribbon beside them; back from another tab, Ctrl+F2 toggles the caret's block", MK03);
            await Case("MK04 marks on a table's rows and an HTML block (the user's 68): Ctrl+F2 in a row marks that row, not the table's top, two rows each their own, again in a row takes its mark off; after a click on an HTML block's rendering Ctrl+F2 marks and unmarks the HTML block, not the paragraph the caret was in; reopened, the row's mark on its row; source mode marks the caret's row line", MK04);
            await Case("MK05 marks' follow-ups (todo 54): an untitled document's marks kept over a switch to another tab and back; reading mode with nothing selected, Ctrl+F2 marks the block at the window's top and again takes it off; a ribbon clicked with the real mouse takes its mark off; the text unchanged", MK05);
            await Case("SEL01 a drag to select with the left button held (the user's 70): pressed in the first paragraph, moved slowly down over paragraphs, a list, a table and code, held still now and then, right after a letter typed - with the file tree, with the outline, in source mode: the selection starts in P1, ends under the pointer and grows at every step, and the page never hears the button go up before the release", SEL01);
            await Case("SEL03 a drag to select that makes the page scroll (the user's 70, \"拖动到滚动时候就会丢\"): a long document, pressed in Q3, held at the editor's bottom edge and then below it, back into the text - with the outline, without a side pane, in source mode: while held the page keeps scrolling and the selection keeps growing from Q3, it is still there back in the text, and the page hears no button-up before the release", SEL03);
            await Case("SEL04 SEL03 in a very long document (3600 paragraphs, 360 headings in the outline, past the long-document size), as the user had it with the outline open: the drag held at the bottom edge and below keeps scrolling and selecting, the wheel with the button held too, nothing lost", SEL04);
            await Case("SEL05 a press inside the selection there is and a drag from it (the user's 70): a new selection from the press, not a drag of the selected text that the editor drops nowhere (nothing selected, nothing moved, as if the button had been let go); the document unchanged", SEL05);
            await Case("SEL06 a long drag that scrolled the page, let go at the editor's bottom edge (the user's 70b): the page stays where the drag ended, not back at the selection's start; the selection kept, its end in view", SEL06);
            await Case("MK02 the marks' keys are in Settings > Shortcuts; Next mark given Alt+Shift+F2 answers it and F2 then does nothing", MK02);
            await Case("HD01 View > Hide Done Items in the real menu: in reading mode items struck through whole and ticked tasks fold, each run one line a real click opens; an ordered list keeps its numbers; a paragraph with a few words struck stays; the text unchanged; off, nothing hidden", HD01);
            await Case("HD02 the line of a folded run of done items follows the interface language: changed in Settings > General by its list (real clicks), back to the document the line is in the new language in reading mode and in the visual editor", HD02);
            await Case("OL08 a drag in the outline with File > Open Folder's shortcut stored as no key: no picker opens, no key of no key is taken as a shortcut (the user's 32)", OL08);
            await Case("OL09 a heading chosen in the outline, then clicked in the document, then Ctrl+A (a real mouse and keys): the page stays where the outline put it at every frame; a section dropped where a heading in it would go past level 6: refused, a card names the heading, its level and the one it would be", OL09);
            await Case("OL07 a heading dragged in the outline moves its section: A dropped below B goes after B's section with its sub-section, one Ctrl+Z puts it back, B dropped onto A becomes A's last sub-section a level down; in reading mode a drag moves nothing", OL07);
            await Case("PY01 the Chinese IME (Microsoft Pinyin) typing through the keyboard into the visual editor: pinyin committed once, full-width brackets one each with none put in by the editor, the host's text the editor's", PY01);
            await Case("BL01 blank lines survive a visual edit and a save: 1 at the start, 2, 4, 2, 3, 5 and 2 between blocks, 1 at the end", BL01);
            await Case("KS01 a document past 150,000 characters, one key typed and saved with Ctrl+S: the file is the reader's text with that key in it and nothing else", KS01);
            await Case("BL02 Settings > Editor > \"Show extra blank lines\": on, empty lines keep their height in reading mode and an HTML export; off (the default), both collapse them as before", BL02);
            await Case("MN03 minimized, written to, restored without activation: the editor's web view gets its size back", MN03);
            await Case("MN04 F11 in and out of full screen, then minimized and brought back as a person does: the window works", MN04);
            await Case("MN05 F11 in and out of full screen, minimized, then a file opened from Explorer: the window comes back working", MN05);
            await Case("DP01 the window is per-monitor DPI aware (not stretched, so not blurred, on a scaled screen)", DP01);
            await Case("DR01 files dragged from Explorer onto the editor: a Markdown file opens, a picture goes into the document", DR01);
            await Case("DS01 one file dragged from Explorer: Open and Send to phone areas show during the drag; on the main area it opens, on the strip a card comes first, Send sends it without opening it", DS01);
            await Case("DS02 three files (.md, .markdown, .txt) dragged to the strip and sent one by one while words typed in the document shown all arrive and the tab stays; the same file again is the next version", DS02);
            await Case("DS03 what a drop comes to: other files left out and counted, a picture alone gets no strip, a folder gives its own documents, 25 documents are not taken, 500 files do not stall the card", DS03);
            await Case("DS04 a file's row dragged from the side bar to the strip is sent and not moved; three rows chosen with Ctrl and one dragged offers all three", DS04);
            await Case("DS05 several rows chosen with Ctrl and Shift, their menu's Send n documents to phone; with two phones one unticked on the card gets nothing, and the next card remembers", DS05);
            await Case("DS06 no phone: the card says so and opens Phone reading, then comes back; Cancel sends nothing and uses no version; with Send to phone off there is no strip and no menu entry", DS06);
            await Case("DS07 unsaved words of the document shown and of a background tab are what the phone gets; a document with diagrams, a formula and a picture rendered off screen is the same as sent from the editor", DS07);
            await Case("DS08 the relay's allowance against the whole batch on the card: over the size per document, fitting with its picture made smaller, over today's uploads, over the space left, nothing left today", DS08);
            await Case("DS09 own storage: three files dragged to the strip reach both stand-in phones, no allowance line; one phone chosen; the storage not reached part way, then tried again", DS09);
            await Case("DS10 part way: cancelled from the status bar, the relay not reached, the day's uploads used up, a short wait asked for - each document's result said, the unsent tried again", DS10);
            await Case("DS11 a file deleted and one locked between the card and the send fail alone; a 9 MB text file is not rendered; a second drop while the queue runs joins it", DS11);
            await Case("DS12 closing while the queue runs: another window open asks nothing; the last window asks, Keep sending stays, Stop sending and close ends cleanly", DS12);
            await Case("DS13 a drag from the side bar is steady: nothing over the side bar, the areas over the editing area only, gone back over the side bar, lit strip, Esc, out and back, a move in the tree - each change at the area's edge only", DS13);
            await Case("DS14 files from Explorer: nothing over the side bar (a drop there opens, as before), the areas over the editing area; the side bar on the right and hidden; the words read in four themes", DS14);
            await Case("DS15 a drag held still over the editing area keeps its areas (Open 6 s, the strip 4 s), then drops on the strip - from Explorer and from the side bar, the side bar at the left and the right", DS15);
            await Case("DS16 the editor's web view made again after the window was up: a drag from Explorer held still over the editing area keeps its areas, the strip gives the card, Open opens", DS16);
            await Case("DM01 the window's top edge is drawn in the app's theme, and a dialog's smoke covers it too: the top row matches the row under it, light and dark", DM01);
            await Case("TH02 View > Theme > Reload themes finds a new theme file and a renamed one; the window draws in the custom theme's base whatever the built-in setting says", TH02);
            await Case("WP01 a web page pasted: headings with #, code fenced with its language and without line numbers, Google Docs bold and italic, late-loaded and relative pictures by their real addresses; with Insert web image copying, its pictures are copied beside the document and their addresses replaced", WP01);
            await Case("ER01 a page message handler that throws stays subscribed and the message still reaches the other handlers; an exception out of an event handler XAML calls is logged and the app goes on", ER01);
            await Case("DG01 a dialog wears the custom theme (its surface and text colours), and the system's colours again without it", DG01);
            await Case("PM01 the Paragraph menu's checks follow the caret: Table stays unchecked after its dialog is cancelled, Quote and Table are checked with the caret in a quote and a table", PM01);
            await Case("OL02 two long documents scrolled to their middle, switched between: the outline does not mark another heading of the document being left", OL02);
            await Case("OL03 the outline marks the heading being read as soon as the page is shown again (back from the settings), without a scroll", OL03);
            await Case("BK01 the settings left by the title bar's back button three times, sections picked in between: the back button is there each time, goes back to the editor page, nothing thrown", BK01);
            await Case("OL01 tabs switched back and forth, quickly and slowly: every heading with headings under it stays expanded in the outline", OL01);
            await Case("LD01 a load the editor gives back rewritten is loaded once more and keeps the file's text; one rewritten again is taken after that one retry, not retried without end", LD01);
            await Case("NV01 the editor page is never taken to another address: a script sending it to a web site is refused, and the document is still there", NV01);
            await Case("VM01 Vim's search in source mode on a long document: / and the letters typed after it go into the search box, nothing into the document, and Enter goes to the match", VM01);
            await Case("TX01 Settings > Appearance: the theme chosen in its own drop-down, from Dark and from Dracula to Light, leaves the drop-down drawn", TX01);
            await Case("PP01 the print preview under a dark custom theme (Dracula): the page and its margins white, the theme's colour back after", PP01);
            await Case("CV01 a very long document left (a tab switched to, the tab closed) is covered at once and uncovered when the next is on the page; a close cancelled at the save question covers nothing", CV01);
            await Case("XF01 a file changed outside: unchanged here, it is offered again and reloaded; with changes here, Keep keeps them; without asking, reloaded at once; with changes here and the asking off, still asked (the asking's old meaning), and with \"reload even with unsaved changes\" on, reloaded at once and kept as a copy, one undo back; a tab in the background asks when shown; deleted, the document turns unsaved", XF01);
            await Case("XF03 a file put back to what this window wrote before its last save (a sync folder): asked even with the asking off, the default keeps the reader's text and writes it again, the older version taken is undone by Ctrl+Z", XF03);
            await Case("XF02 a file changed outside while changed here: neither version is lost - a real Enter keeps the reader's (nothing typed into the document), the disk's kept as a copy; Reload keeps the reader's as a copy and one undo away; a change inside the second after a save is offered once it is over; one not seen at all is not written over by the API's save (changed_on_disk; the reader asked even with reloading off) or by hand (asked, Cancel the default); auto-save writes nothing while asked", XF02);
            await Case("DESK01 a file on the desktop saved with Ctrl+S and the app closed: its icon is where it was (Auto arrange off), after the desktop is read again too, and nothing else is left in the folder", DESK01);
            await Case("DESK02 a save cut off between the replace's two renames (no file under the name, the content before it aside as \"~RF\", the new content in the save's hidden temp): opened from Open Recent, the new content is shown and back on disk under its name, a notice says so, nothing else is left", DESK02);
            await Case("SS01 the settings in a narrow window: the items end left of the scroll bar, not under it", SS01);
            await Case("LS01 the interface language changed in the settings' General section, which was reached from Help > About: the settings are built again on General, not on About", LS01);
            await Case("KU01 Keep unsaved changes when closing: every window closes without asking, the app exits, and started again it has the titled and the untitled document back as they were, unsaved, without a recovery question", KU01);
            await Case("KU02 Keep unsaved changes when closing: the web view's browser process ended first (as an update of the app does) and the window closed while the new page loads, before it can answer - the window still closes without a question and the untitled document in a tab not shown comes back with its text", KU02);
            await Case("KU03 Keep unsaved changes when closing: the web view's browser process ended first and the window closed at once - it closes without a question and the untitled document in a tab not shown comes back with its text", KU03);
            await Case("KU04 Keep unsaved changes when closing: a page that does not hand its text over - the window still closes without a question, and the titled document's edit and the untitled document come back with the text the app had", KU04);
            await Case("KU05 Keep unsaved changes when closing off: the web view's browser process ended and the window closed while the new page loads - the unsaved untitled document is asked about as ever, and cancelled the window stays with both documents and their text", KU05);
            await Case("PS01 the side pane on the right (Settings > View): right of the document, which is not mirrored; its splitter dragged left widens it; off, it is on the left again", PS01);
            await Case("PS03 the side pane's keys: in the document Ctrl+Shift+B opens it at its files, Ctrl+Shift+O goes to its outline, again closes it, a block folded away opened out by its key", PS03);
            await Case("XM04 the outline's and a link's menus by real right-clicks: Copy link to heading copies a Markdown link to the Beta heading, Collapse all and Expand all fold and open the outline, hovering the link shows its address in the tooltip, Edit link chooses the address and typing replaces it", XM04);
            await Case("XM09 context menus by real right-clicks where XM01 and TM01 do not reach: a heading, a list item, a picture, a plain text file, a folder in the tree, a recent folder on the home page, and the menu key and Shift+F10 in a paragraph", XM09);
            await Case("XM07 the editor's context menu in German, French, Russian, Portuguese, Polish, Turkish, Finnish, Greek and Hungarian against English: its width, its longest entry and a screenshot each; no wider than half the screen", XM07);
            await Case("XM06 a greyed menu item says why: a tab of a document not saved yet, Add to favourites with the list full (how many it holds), Reopen with encoding with changes not saved", XM06);
            await Case("XM05 the context menu's format buttons show the format right-clicked: Bold pressed in bold text, Italic in italic, none in plain text; Bold pressed there takes the bold off and shows off after", XM05);
            await Case("XM10 a word with several formats (***x***, <u>**x**</u>, ~~**x**~~) right-clicked: the menu shows each pressed; the inner one pressed comes off and leaves the others, and the one left comes off by the next menu or its shortcut", XM10);
            await Case("XM11 Ctrl+A in a paragraph of a word with several formats (the marks selected too), then right-clicked: the menu shows every format pressed, not only the outermost; the inner one pressed comes off and a second press puts it back, one it lacks goes on once; with plain text selected too, none is pressed", XM11);
            await Case("XM12 a format pressed with the caret alone in plain text waits for the text typed, as in Word: Ctrl+B twice leaves the text as it was, the Shift+F10 menu showing Bold pressed in between; Bold from a real right-click's menu then a click on another line leaves no empty marks; Italic from the Shift+F10 menu twice the same; Ctrl+B then \"abc\" is **abc**, Ctrl+B and Ctrl+I both, Ctrl+B twice plain; one Ctrl+Z takes the letters out with their marks", XM12);
            await Case("DC01 File > Check Document lists a picture and a linked file not there, a link to a heading the document lacks and a formula that cannot be drawn, nothing for what is fine; a row clicked finds its place; mended, nothing listed", DC01);
            await Case("NP01 File > Check Document names a picture on another computer without looking for it and leaves a link there alone; a PDF export's page loads no //host picture (audit review 2026-12-23, 2.1)", NP01);
            await Case("QO01 File > Quick Open by Ctrl+P in the editor: letters of a name in order find files in the side pane folder's subfolders (not a hidden folder's), Down then Enter opens the second, Esc opens nothing", QO01);
            await Case("QO02 Quick Open with favourite files: \"plan\" lists a favourite deeper down ahead of plan.md itself; nothing typed lists the favourites ahead of the file opened lately; Enter opens the favourite", QO02);
            await Case("PS02 with View > Show files and outline together on, the side pane shows the files above and the outline below: the bar between them dragged moves the line, a title clicked folds its block and opens it, both kept with the pane closed and opened; a plain text without headings folds the outline by itself", PS02);
            await Case("HU01 a launch with a file while the running instance's window thread is held 13 s, then three at once: no second instance, each launch ends by itself, the files open in the running one (audit 2026-12-23 P6)", HU01);
            await Case("HU02 the app's keyboard hook while its window thread is held 3 s: a letter typed is not held back by it, and Ctrl+Shift+O after works without the window activated again (audit 2026-12-23 P7)", HU02);
            await Case("HU03 1500 files made in the folder the tree shows, then deleted: the rows follow, nothing looked for on disk on the window's thread (audit 2026-12-23 P8)", HU03);
            await Case("HU04 the side pane's Files and Outline switched three times: the folder is not listed again, a file made meanwhile is in the tree (audit 2026-12-23 P19)", HU04);
            await Case("HU05 40 letters typed: the status bar laid out less than once a key (audit 2026-12-23 P24)", HU05);
            await Case("HU06 a custom theme chosen and a window opened and closed read no theme file again; a theme file added is listed at once (audit 2026-12-23 P24)", HU06);
            await Case("HU07 six web pictures from a server that never answers and a picture on disk: the one on disk drawn within 8 s (audit 2026-12-23 P24)", HU07);
            await Case("HU08 Quick Open with a favourite on a computer that does not answer comes at once; a name typed fast among 20,000 files does not hold the window's thread; the folder search looks at no folder on it (audit 2026-12-23 P20, P24)", HU08);
            await Case("HU09 three windows opened and closed start no watchdog thread of their own (audit 2026-12-23 P14)", HU09);
            await Case("HU10 the folder search leaves an online-only file unread and does not walk a junction to the folder above (audit 2026-12-23 P10)", HU10);
            await Case("HU12 Ctrl+A in the folder search's box while the window's thread is held: the key the app registers and then does not take reaches the box (audit 2026-12-23 P7)", HU12);
            await Case("HU13 keys typed into the document while the window's thread is held reach it in order, a shortcut among them: Delete, Left, X and Q, Ctrl+A, Z (review of 2026-12-23, 5.2)", HU13);
            await Case("HU14 the window's thread held, keys typed in Notepad, this app's shortcuts among them: all reach Notepad in order, none is run in the app's document (review of 2026-12-23, 5.2)", HU14);
            // An edition's own cases (Edition.<name>.cs beside this file, in the edition's repository); none here.
            var editionCases = new List<(string Name, Func<List<string>, Task> Run)>();
            EditionCases(editionCases);
            foreach (var (name, run) in editionCases) await Case(name, run);
            // Last: it ends the test host.
            await Case("PF01 measured: a 300 KB document opened, typed into and saved; the memory with two windows", PF01);
            await Case("PF03 profiled: where the host's CPU goes while it opens 300 KB documents", PF03);
            await Case("HJ01 measured: the scroll bar while a long document is drawn - predicted heights (pretext) against the old estimate, with Windows' fonts", HJ01);
            await Case("HJ02 measured: where a heading far down lands when the outline jumps to it while a long document is drawn, and once drawn - predicted heights against the old estimate", HJ02);
            await Case("PF02 measured: a cold start with a document on the command line, then the window closed", PF02);
            await Case("Q01 two windows closed one after the other: the process exits (it stayed, headless)", Q01);
        }
        catch (Exception e)
        {
            environmentError = e.Message;
        }
        var failed = results.Count(r => !(bool)r["passed"]!);
        var summary = Summary(environmentError, partial: false);
        WriteResult(summary);
        Console.WriteLine(summary.ToString(Formatting.Indented));
        Console.Out.Flush();
        // Ended here, whatever a case left running: a thread of its own not in the background (a drag's source window never
        // pressed) kept the process going after Main returned - the results written, the run waited on until stopped as
        // gone quiet, and none of them taken.
        Environment.Exit(environmentError != null ? 3 : failed > 0 ? 1 : 0);
        return 0;
    }

    /// <summary>
    /// The run's result as result.json holds it. Partial: written after each case, so a run stopped before its end (the
    /// driver ended, or held and stopped from outside) leaves the cases it got through, with the run marked unfinished.
    /// </summary>
    private static JObject Summary(string? environmentError, bool partial)
    {
        var summary = new JObject
        {
            ["started"] = runStarted.ToString("O"),
            ["seconds"] = Math.Round((DateTime.UtcNow - runStarted).TotalSeconds, 1),
            ["environmentError"] = partial ? $"the run did not finish: {results.Count} case(s) done, after {currentCase}" : environmentError,
            ["passed"] = results.Count(r => (bool)r["passed"]!),
            ["failed"] = results.Count(r => !(bool)r["passed"]!),
        };
        if (partial) summary["partial"] = true;
        summary["cases"] = new JArray(results);
        return summary;
    }

    /// <summary>result.json replaced whole (written beside it, then moved over it): a reader never meets half a file.</summary>
    private static void WriteResult(JObject summary)
    {
        var part = outputFile + ".part";
        File.WriteAllText(part, summary.ToString(Formatting.Indented));
        // A moment's sharing violation (a virus scanner reading the file just written) is waited out.
        for (var attempt = 0; ; attempt++)
        {
            try { File.Move(part, outputFile, true); return; }
            catch (IOException) when (attempt < 10) { Thread.Sleep(200); }
        }
    }

    /// <summary>The cases so far into result.json after each case; a failure to write it fails no case.</summary>
    private static void WritePartialResult()
    {
        if (outputFile.Length == 0) return;
        try { WriteResult(Summary(null, partial: true)); }
        catch (Exception e) { Console.Error.WriteLine($"{currentCase}: the result so far not written: {e.Message.Split('\n')[0]}"); }
    }

    /// <summary>Connects, retrying while the endpoint is not there yet (a host that has just started), up to ~30 s.</summary>
    private static async Task<Client> Connect()
    {
        for (var attempt = 0; ; attempt++)
        {
            await Task.Yield();
            try { return new Client(endpoint); }
            catch (TimeoutException) when (attempt < 30) { }
        }
    }

    private static readonly string[] AllScopes = { Scopes.AppRead, Scopes.DocumentRead, Scopes.DocumentWrite, Scopes.DocumentSave, Scopes.WindowFocus, Scopes.SettingsRead, Scopes.SettingsWrite, Scopes.WindowView };

    // The case running now: its name and purpose are the client name the test window's title shows, so whoever
    // watches the screen sees what the case is checking.
    private static string? currentCase;

    private static Task<JToken> Initialize(Client c, string name) => c.Call("system.initialize", new
    {
        apiVersion = 1,
        client = new { id = "0f0f0f0f-0000-4000-8000-00000000e2e0", name = CaseCatalog.Label(currentCase) ?? name, version = "1" },
        requestedScopes = AllScopes,
    });

    private static async Task<Client> Session(string name)
    {
        var c = await Connect();
        await Initialize(c, name);
        return c;
    }

    private static async Task WaitForWindow(Client c)
    {
        for (var i = 0; i < 300; i++)
        {
            var windows = (JArray)(await c.Call("window.list"))["windows"]!;
            if (windows.Count > 0) return;
            await Task.Delay(100);
        }
        throw new InvalidOperationException("the test host opened no window");
    }

    private sealed class CaseFailed : Exception { public CaseFailed(string m) : base(m) { } }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new CaseFailed(what);
    }

    private static async Task Case(string name, Func<List<string>, Task> body)
    {
        if (only != null && !only.Any(o => name.StartsWith(o + " "))) return;
        if (!CaseCatalog.Knows(name)) Console.Error.WriteLine($"note: {name.Split(' ')[0]} is missing from CaseCatalog.cs (its tier and areas, or its purpose)");
        currentCase = name.Split(' ')[0];
        // Pictures (SHOT...) and measurements (PF...) are taken only when asked for by name: never part of a run of every case.
        if ((name.StartsWith("SHOT") || name.StartsWith("PF") || name.StartsWith("HJ")) && only == null) return;
        var notes = new List<string>();
        // A person's mouse or keys a moment ago would be in the case's way: it waits for the desktop to be left alone.
        var quiet = await WaitForQuietDesktop(1000);
        if (quiet != null) notes.Add(quiet);
        // A dialog an earlier case left open (an unsaved document's "save?") would hold this case's dialogs back and take
        // its keys: closed first, and named, so the case that left it can be found.
        try
        {
            using var dialogs = await Session("e2e dialogs").WaitAsync(TimeSpan.FromSeconds(5));
            var closed = (JArray?)(await dialogs.Call("test.dialogs.dismiss", new { }).WaitAsync(TimeSpan.FromSeconds(10)))["closed"];
            if (closed != null && closed.Count > 0) notes.Add("closed a dialog an earlier case left open: " + string.Join(", ", closed));
            // The case and its purpose in the test window's title for the whole case (the client name shows only for a
            // moment, when a document is written).
            await dialogs.Call("test.app.caseLabel", new { label = CaseCatalog.Label(currentCase) }).WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (Exception) { /* no test host yet, or one without the hook */ }
        var front = await TakeForeground();
        if (front != null) notes.Add(front);
        // What the host holds before the case and after it (CaseFootprint.cs): what the cases before left, and what this one
        // leaves.
        var before = await TakeFootprint();
        var watch = Stopwatch.StartNew();
        try
        {
            // Every case is bounded: a hang is a failure with what it got to, never a run that never ends.
            var run = body(notes);
            // Pictures in several languages take their time; RD02 opens six windows in two themes and measures each menu
            // (about 110 s on its own, so a busy machine took it past two minutes); any other case that runs past two minutes
            // is stuck.
            var limit = name.StartsWith("SHOT") || name.StartsWith("PR32") ? 900 : name.StartsWith("RD02") ? 300 : name.StartsWith("HJ01") ? 600 : name.StartsWith("HJ02") ? 360 : name.StartsWith("JT02") ? 1800 : name.StartsWith("JT03") ? 1200 : name.StartsWith("JT04") ? 900 : name.StartsWith("LT01") ? 300 : name.StartsWith("SV01") || name.StartsWith("SC01") ? 600 : name.StartsWith("SR03") || name.StartsWith("SR05") ? 300 : name.StartsWith("SR04") ? 420 : name.StartsWith("MM01") ? 600 : name.StartsWith("DS15") ? 600 : name.StartsWith("DS") ? 480 : name.StartsWith("RT") ? 300 : name.StartsWith("PR45") ? 240 : 120;
            if (await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(limit))) != run) throw new CaseFailed($"the case did not finish within {limit} s");
            await run;
            QueuedWorkThatThrew(notes);
            var ms = watch.ElapsedMilliseconds;
            var after = await TakeFootprint();
            var footprint = NoteFootprint(before, after, notes);
            await LetGoOfUnsaved(after, notes);
            results.Add(new JObject { ["name"] = name, ["passed"] = true, ["ms"] = ms, ["notes"] = new JArray(notes), ["footprint"] = footprint });
            WritePartialResult();
        }
        catch (Exception e)
        {
            // A call that got no answer: what the screen showed (a dialog holding the window, say) is the first clue.
            if (e is TimeoutException || e is CaseFailed && e.Message.Contains("did not finish"))
            {
                notes.Add("screen at the timeout: " + Screenshot(name.Split(' ')[0] + "-timeout-" + DateTime.Now.ToString("HHmmss")));
                // And the host's threads at that moment: a window's UI thread stuck shows nothing in the log.
                notes.Add("host dump at the timeout: " + HangDump(name.Split(' ')[0] + "-timeout-" + DateTime.Now.ToString("HHmmss")));
            }
            else
            {
                // Any other failure: the screen and where the keyboard was, for what the case could not say itself.
                notes.Add("at the failure: " + FailureEvidence(name.Split(' ')[0]));
                try { await DiagnoseWebViews(notes); } catch (Exception d) { notes.Add("no web view diagnosis: " + d.Message.Split('\n')[0]); }
            }
            QueuedWorkThatThrew(notes);
            var ms = watch.ElapsedMilliseconds;
            var after = await TakeFootprint();
            var footprint = NoteFootprint(before, after, notes);
            // Not after a case still running (a timeout): what it holds may be what it is stuck on.
            if (!(e is TimeoutException || e is CaseFailed && e.Message.Contains("did not finish"))) await LetGoOfUnsaved(after, notes);
            results.Add(new JObject { ["name"] = name, ["passed"] = false, ["ms"] = ms, ["error"] = e is CaseFailed ? e.Message : e.ToString(), ["notes"] = new JArray(notes), ["footprint"] = footprint });
            WritePartialResult();
        }
    }

    private static readonly HashSet<string> queuedWorkLogsSeen = new();

    /// <summary>
    /// Work queued for a window that threw (the close crash's kind, 0xc000027b): the guard (TryEnqueueSafe) keeps the app
    /// running and writes a DispatcherQueueCallback log, which would otherwise go unseen. Each new one is named in the notes
    /// of the case it came in, with the work and the exception's first lines.
    /// </summary>
    private static void QueuedWorkThatThrew(List<string> notes)
    {
        try
        {
            if (!Directory.Exists(testRoot)) return;
            foreach (var log in Directory.GetFiles(testRoot, "*-DispatcherQueueCallback.log", SearchOption.AllDirectories).OrderBy(f => f))
            {
                if (!queuedWorkLogsSeen.Add(log)) continue;
                var lines = File.ReadAllLines(log).SkipWhile(l => l.Length > 0).Skip(1).Take(3).Select(l => l.Length > 220 ? l[..220] : l);
                var note = $"QUEUED WORK THREW ({Path.GetFileName(log)}): {string.Join(" | ", lines)}";
                notes.Add(note);
                Console.Error.WriteLine($"{currentCase}: {note}");
            }
        }
        catch (Exception e) { notes.Add("no scan of the queued-work logs: " + e.Message.Split('\n')[0]); }
    }

    // What one failure used to take with it: a page message handler that threw was detached for good (the outline or
    // the selection stopped following the page), and an exception out of a click handler ended the process.
    private static async Task ER01(List<string> notes)
    {
        using var c = await Session("e2e ER01");
        var id = await Open(c, Fixture("er01.md", "# ER01\n"));
        var windowId = await WindowIdOf(c, id);
        var got = await c.Call("test.events.throwingHandler", new { windowId });
        notes.Add("two messages, a handler throwing on the first: " + got.ToString(Newtonsoft.Json.Formatting.None));
        Check((int)got["throwing"]! == 2, "a handler that threw on the first message still gets the second");
        Check((int)got["other"]! == 2, "the other handler gets both messages");

        var logs = Path.Combine(testRoot, "logs");
        var before = Directory.Exists(logs) ? Directory.GetFiles(logs, "*XamlUnhandledException*").Length : 0;
        await c.Call("test.app.throwUnhandled", new { windowId });
        // A process the exception ends takes a few seconds to go (Windows Error Reporting first).
        await Task.Delay(4000);
        var alive = !Process.GetProcessById(hostPid).HasExited;
        notes.Add($"after an exception out of an event handler: process alive={alive}");
        Check(alive, "an exception out of an event handler does not end the app");
        await c.Call("system.ping");
        var after = Directory.Exists(logs) ? Directory.GetFiles(logs, "*XamlUnhandledException*").Length : 0;
        Check(after > before, "the exception is in the log");
    }

    // A web page pasted as Windows hands it over (CF_HTML with the page's address), its pictures on a small server here.
    private static async Task WP01(List<string> notes)
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAAAE0lEQVR4nGPQqDhBEmIY1UALDQCJj7QBup2ubwAAAABJRU5ErkJggg==");
        var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
        var served = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (true)
            {
                System.Net.Sockets.TcpClient client;
                try { client = await server.AcceptTcpClientAsync(); } catch { return; }
                using (client)
                {
                    var stream = client.GetStream();
                    var reader = new StreamReader(stream);
                    var request = await reader.ReadLineAsync() ?? "";
                    while (!string.IsNullOrEmpty(await reader.ReadLineAsync())) { }
                    lock (served) served.Add(request);
                    var header = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: image/png\r\nContent-Length: {png.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(header);
                    await stream.WriteAsync(png);
                }
            }
        });
        using var c = await Session("e2e WP01");
        var file = Fixture("wp01.md", "# WP01\n\n");
        var folder = Path.Combine(Path.GetDirectoryName(file)!, "wp01-images");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        var id = await Open(c, file);
        var windowId = await WindowIdOf(c, id);
        var site = $"http://127.0.0.1:{port}";
        var fragment = "<h2>Pasted</h2><p>Some <span style=\"font-weight:700\">bold</span> text.</p>"
            + "<pre class=\"prettyprint\"><code class=\"language-python\">print(1)\nprint(2)\n</code><ul class=\"pre-numbering\"><li>1</li><li>2</li></ul></pre>"
            + $"<p><img src=\"{site}/direct.png\" alt=\"direct\"></p>"
            + $"<p><img src=\"data:image/gif;base64,R0lGODlhAQABAAAAACw=\" data-original=\"{site}/lazy.png\" alt=\"lazy\"></p>"
            + "<p><img src=\"img/relative.png\" alt=\"relative\"></p>";
        var html = $"Version:0.9\r\nStartHTML:0\r\nEndHTML:0\r\nStartFragment:0\r\nEndFragment:0\r\nSourceURL:{site}/article/page.html\r\n<html><body><!--StartFragment-->{fragment}<!--EndFragment--></body></html>";
        try
        {
            // The page showing this document before anything is pasted: pasted at once after the open, it landed in the
            // document the page still held, and the load that followed put "# WP01" back over it (seen on Windows 10).
            await WaitForPage(c, id, t => t.Contains("# WP01"), "the opened document");
            // Kept on the web: the conversion alone.
            await c.Call("test.images.webAction", new { windowId, action = "none" });
            await c.Call("test.editor.focus", new { windowId });
            await c.Call("test.paste.html", new { windowId, html });
            string text = "";
            await Eventually(async () => (text = (string)(await Get(c, id))["text"]!).Contains("relative"), 5000);
            notes.Add("kept on the web: " + text.Replace("\n", "\\n"));
            Check(text.Contains("## Pasted"), "a heading is written with #");
            Check(text.Contains("**bold**"), "bold given by style is bold");
            Check(text.Contains("```python\nprint(1)\nprint(2)\n```") && !text.Contains("- 1"), "code is fenced with its language, without its line numbers");
            Check(text.Contains($"]({site}/direct.png)") && text.Contains($"]({site}/lazy.png)") && text.Contains($"]({site}/article/img/relative.png)"), "pictures by their real addresses: the late-loaded one's and the relative one's made absolute");

            // Copied beside the document: the three pictures fetched and their addresses replaced.
            await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text = "# WP01\n\n", reveal = "document" });
            await c.Call("test.images.webAction", new { windowId, action = "copy", path = "./wp01-images" });
            await c.Call("test.editor.focus", new { windowId });
            await c.Call("test.paste.html", new { windowId, html });
            await Eventually(async () => !(text = (string)(await Get(c, id))["text"]!).Contains(site) && text.Contains("relative"), 8000);
            var copied = Directory.Exists(folder) ? Directory.GetFiles(folder).Length : 0;
            notes.Add($"copied: {copied} file(s); served {string.Join(", ", served)}; text: {text.Replace("\n", "\\n")}");
            Check(!text.Contains(site), "with Insert web image copying, no picture is left on the web");
            Check(copied == 3 && text.Contains("](./wp01-images/") && !text.Contains("wp01-images\\"), "the three pictures are copied beside the document and the document points at them, with /");
            Check(text.StartsWith("# WP01\n\n## Pasted"), "the pasted heading is a block of its own after the document's");
        }
        finally
        {
            try { await c.Call("test.images.webAction", new { windowId, action = "none" }); } catch { }
            try
            {
                await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text = "# WP01\n\n", reveal = "document" });
                await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) });
            }
            catch { }
            server.Stop();
        }
    }

    // A restored tab once came back from the editor with a long document rewritten (its tables laid out again, its raw
    // HTML changed) and the host took that as the file's text. The test host has the next loads come back rewritten.
    private static async Task LD01(List<string> notes)
    {
        using var c = await Session("e2e LD01");
        var other = await Open(c, Fixture("ld01-other.md", "# other\n"));
        var windowId = await WindowIdOf(c, other);
        const string text = "# LD01\n\n|a|b|\n|-|-|\n|1|22|\n\n<div align=\"center\">raw</div>\n";
        var retries = LogLines("loading the text once more").Count;

        await c.Call("test.editor.rewriteLoads", new { windowId, count = 1 });
        var id = await Open(c, Fixture("ld01.md", text));
        string Body(JToken doc) => ((string)doc["text"]!).Replace("\r\n", "\n");
        JToken doc = await Get(c, id);
        await Eventually(async () => LogLines("loading the text once more").Count > retries, 5000);
        await Task.Delay(800);
        doc = await Get(c, id);
        notes.Add($"rewritten once: saved={doc["saved"]}, {Body(doc).Length} chars (file {text.Length}); log: {LogLines("the editor rewrote the text it was given").LastOrDefault()?.Trim()}");
        Check(Body(doc) == text, "rewritten once: the document holds the file's text, not the rewrite");
        Check((bool)doc["saved"]!, "rewritten once: the document is still saved");
        Check(LogLines("loading the text once more").Count == retries + 1, "rewritten once: loaded once more");
        Check(LogLines("the editor rewrote the text it was given").Any(l => l.Contains("table 1,")), "the log says what kind of lines were rewritten (one table row)");

        // Rewritten every time: one retry, then taken as it is (the editor's own normalization, as before). A document's
        // first load is the one checked (a tab switched back to keeps what its first load gave): a new one.
        retries = LogLines("loading the text once more").Count;
        await c.Call("test.editor.rewriteLoads", new { windowId, count = 2 });
        var again = await Open(c, Fixture("ld01-again.md", text));
        await Eventually(async () => LogLines("rewritten again; taken").Count > 0, 6000);
        await Task.Delay(800);
        doc = await Get(c, again);
        notes.Add($"rewritten twice: {Body(doc).Length} chars, retries {LogLines("loading the text once more").Count - retries}");
        Check(LogLines("loading the text once more").Count == retries + 1, "rewritten twice: one retry only");
        Check(Body(doc).Contains("rewritten"), "rewritten again: taken as the editor gave it");
        await c.Call("test.editor.rewriteLoads", new { windowId, count = 0 });
    }

    // A link the page did not take for itself (raw HTML in reading mode, once) took the whole editor to the site, over
    // every tab of the window, with no way back. Not a click here (that opens the reader's browser): a script sending the
    // page away, which the host refuses the same way, and says so in its log.
    private static async Task NV01(List<string> notes)
    {
        using var c = await Session("e2e NV01");
        const string text = "# NV01\n\nText that stays.\n\n<p><a href=\"https://example.com/nv01\">a link in raw HTML</a></p>\n";
        const string address = "https://example.com/nv01-script";
        var id = await Open(c, Fixture("nv01.md", text));
        var windowId = await WindowIdOf(c, id);
        async Task<string> Eval(string script) => (string?)(await c.Call("test.editor.eval", new { windowId, script }))["result"] ?? "";
        await WaitForPage(c, id, t => t.Contains("Text that stays"), "the document");
        var refused = LogLines("navigation away from the editor page refused").Count;
        var unasked = LogLines("a link asked for with no click or key just before").Count;
        var page = await Eval("location.href");
        try
        {
            // Sent through test.editor.eval, it counts as the reader's to WebView2 (it runs the script with a user gesture),
            // so the host takes it as a link from the page. With no click or key of the reader's just before (2 s), it is
            // asked about first, a web address too (the audit of 2026-12-23, M2): Cancel hands nothing over, Open hands it
            // over - which the test host keeps instead of opening a browser (test.links.opened).
            async Task<List<string?>> Opened() => ((JArray)(await c.Call("test.links.opened", new { }))["links"]!).Select(x => (string?)x).ToList();
            // No click or key in the last 2 s, the test window in front or not: asked whatever the previous case did.
            async Task SendAway() { await Task.Delay(2500); await Eval("setTimeout(() => location.assign('" + address + "'), 0); 'sent'"); }
            var openedBefore = (await Opened()).Count;
            await SendAway();
            await Task.Delay(2500);
            string after, shown;
            try
            {
                after = await Eval("location.href");
                shown = await Eval("(document.getElementById('ag-editor-id') || {}).innerText || ''");
            }
            catch (Exception ex) { after = shown = "no editor page: " + ex.Message.Split('\n')[0]; }
            notes.Add($"page {page} -> {after}; log: {LogLines("navigation away from the editor page refused").LastOrDefault()?.Trim()}");
            Check(after == page, $"the page is still the editor ({after})");
            Check(shown.Contains("Text that stays"), "the document is still on the page");
            Check(LogLines("navigation away from the editor page refused").Count > refused, "the log says a navigation was refused");

            // Asked: Cancel the first time, Open the second (sent again).
            foreach (var open in new[] { false, true })
            {
                if (open) await SendAway();
                JToken? asked = null;
                await Eventually(async () => { try { asked = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch { return false; } }, 5000, 100);
                var opened = (await Opened()).Skip(openedBefore).ToList();
                notes.Add($"asked, then {(open ? "Open" : "Cancel")}: {asked?.ToString(Newtonsoft.Json.Formatting.None) ?? "no dialog"}; opened as links: {string.Join(", ", opened)}");
                Check(asked != null && ((string?)asked["content"] ?? "").Contains(address), "the address is asked about, shown whole (the page asked for it with no click or key just before)");
                Check((string?)asked!["defaultButton"] == "close", $"Cancel is the default (default: {asked["defaultButton"]})");
                Check(opened.Count == 0, "nothing is opened while it asks: " + string.Join(", ", opened));
                await c.Call("test.dialog.press", new { windowId, button = open ? "primary" : "close" });
                await Eventually(async () => (opened = (await Opened()).Skip(openedBefore).ToList()).Count > 0, open ? 3000 : 1000, 100);
                if (open)
                    Check(opened.Count == 1 && opened[0] == address, "Open: the address is opened as a link would be (in the browser; kept instead, in a test host): " + string.Join(", ", opened));
                else
                    Check(opened.Count == 0, "Cancel opens nothing: " + string.Join(", ", opened));
            }
            // The host's log is written half a second at a time.
            Check(await Eventually(() => Task.FromResult(LogLines("a link asked for with no click or key just before").Count >= unasked + 2), 3000, 100),
                "the log says each was asked for with no click or key: " + string.Join(" | ", LogLines("a link asked for with no click or key just before").Skip(unasked).Select(l => l.Trim())));
            Check(await Eval("location.href") == page, "the page is still the editor");
            Check(((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n") == text, "the document is unchanged");
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // A reader with Vim keys searched a long document in source mode (/ and a word): the letters did not show in the search
    // box and acted as Vim commands instead (t, f, i, a), one of them throwing in the page. Real keys here (Vim reads
    // keys, not characters typed), on a document about as long as the showcase, with a US English keyboard: a Chinese
    // input method takes / and letters into its composition, and Vim sees nothing at all (the reader's was English).
    private static async Task VM01(List<string> notes)
    {
        using var c = await Session("e2e VM01");
        var text = "# VM01\n\n" + string.Concat(Enumerable.Range(0, 220).Select(i =>
            $"## Section {i}\n\nSome text for section {i}, a few words to read: alpha beta gamma delta.\n\n"
            + (i % 3 == 0 ? $"| a | b |\n| --- | --- |\n| {i} | **{i + 1}** |\n\n" : "")
            + (i % 4 == 1 ? $"```js\nconst v{i} = {i};\n```\n\n" : "")
            + (i == 180 ? "The needle is here.\n\n" : "")));
        var id = await Open(c, Fixture("vm01.md", text));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<string> Eval(string script) => (string?)(await c.Call("test.editor.eval", new { windowId, script }))["result"] ?? "";
        var errors = LogLines("page error").Count;
        var keyboard = IntPtr.Zero;
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "VimMode", value = true });
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = true });
            Check(await Eventually(async () => await Eval("String(!!document.querySelector('.CodeMirror'))") == "true", 10000), "source mode is on");
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(500);
            // A click in the middle of the text as well: in a full run a Chromium window of another case's was in front
            // and took the keys (the case alone passed).
            GetWindowRect(window, out var rect);
            SetCursorPos((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Task.Delay(500);
            Check(GetForegroundWindow() == window, "the test window is in front for the keys: " + FocusInfo(window));
            keyboard = UseEnglishKeyboard();
            await Task.Delay(500);
            notes.Add($"keyboard {keyboard.ToInt64():x} -> US English; keys go to {FocusInfo(window)}");
            Chord("Esc");
            await Task.Delay(300);
            Chord("Slash");
            await Task.Delay(400);
            foreach (var key in "needle") { Chord(key.ToString()); await Task.Delay(120); }
            await Task.Delay(500);
            var box = await Eval("(() => { const i = document.querySelector('.CodeMirror-dialog input'); const a = document.activeElement; return JSON.stringify({ box: i ? i.value : null, active: a ? a.tagName + '.' + String(a.className).slice(0, 40) : null }) })()");
            notes.Add("after / and needle: " + box);
            var typed = ((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n");
            Check(box.Contains("\"box\":\"needle\""), $"the letters are in the search box ({box})");
            Check(typed == text, "nothing went into the document");
            Chord("Enter");
            await Task.Delay(800);
            var line = await Eval("(() => { const cm = document.querySelector('.CodeMirror').CodeMirror; return cm.getLine(cm.getCursor().line) })()");
            notes.Add("the caret's line after Enter: " + JsonConvert.SerializeObject(line));
            Check(line.Contains("needle"), "Enter goes to the match");
            Check(LogLines("page error").Count == errors, "no page error: " + LogLines("page error").Skip(errors).FirstOrDefault()?.Trim());
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            if (keyboard != IntPtr.Zero) UseKeyboard(keyboard);
            try { await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "VimMode", value = false }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // A reader asked for the side pane on the right: the main grid's columns in the other order (a mirrored grid left the
    // pane's content out of place once the splitter resized it). The document still reads left to right, the splitter
    // widens the pane when dragged away from it - now to the left - and the pane's content is laid out again, clickable.
    private static async Task PS01(List<string> notes)
    {
        using var c = await Session("e2e PS01");
        var id = await Open(c, Fixture("ps01.md", "# PS01 heading\n\nSome text on the left of the page.\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        System.Windows.Automation.AutomationElement? Find(string automationId) =>
            Deep.First(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, automationId));
        var widthBefore = (double)await Setting("SidePaneWidth");
        try
        {
            await c.Call("window.setView", new { windowId, bounds = new { x = 20, y = 20, width = 1400, height = 800 }, sidePane = new { open = true } });
            await c.Call("test.settings.set", new { windowId, name = "SidePaneWidth", value = 300.0 });
            await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = true });
            // The folder page shown: its favourites header is what the click after the resize aims at.
            await c.Call("test.folder.open", new { windowId, path = Path.GetDirectoryName(Fixture("ps01.md", "# PS01 heading\n\nSome text on the left of the page.\n"))! });
            await Task.Delay(1500);
            GetWindowRect(window, out var w);
            var middle = (w.Left + w.Right) / 2;
            var pane = Find("NavigationView")?.Current.BoundingRectangle;
            // Where the heading's first letter is on screen, from the test host's own mapping of the page: a mirrored
            // editor puts the page's left edge on the right.
            var at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const r = document.querySelector('#ag-editor-id h1').getBoundingClientRect(); return { x: Math.round(r.left + 4), y: Math.round(r.top + r.height / 2) } })()" }))["result"]!;
            var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
            var headingLeft = (int)screen["x"]!;
            notes.Add($"window {w.Left}..{w.Right}; pane {pane}; heading starts at {headingLeft} (page {at["x"]})");
            Check(pane != null && pane.Value.Left > middle, "the side pane is on the right of the window");
            Check(headingLeft < pane!.Value.Left && headingLeft < middle, "the document reads left to right: its heading starts at the left, not mirrored");

            // The splitter is the pane's left edge: dragged 120 pixels further left, the pane is wider.
            var edge = (int)pane!.Value.Left - 2;
            var y = (int)(pane.Value.Top + pane.Value.Height / 2);
            await Drag(window, (edge, y), (edge - 120, y));
            await Task.Delay(800);
            var widened = (double)await Setting("SidePaneWidth");
            notes.Add($"width 300 -> {widened}");
            Check(widened > 340, $"dragged to the left, the pane is wider ({widened})");

            // Its content laid out again for the new width, where it is drawn: in the pane, and a click on it lands (a
            // mirrored grid left the files and the outline where they were, out of the pane and not to be clicked).
            // The side pane's Outline tab (always there; the favourites header is not, with no favourites): in the pane,
            // and a click on it lands - the pane's page setting goes to the outline. A picture of the window kept to see
            // the pane drawn on the right.
            Screenshot("PS01-widened");
            var wide = Find("NavigationView")?.Current.BoundingRectangle;
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "files" } });
            await Task.Delay(500);
            var outlineTab = wide == null ? null : Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.OrCondition(
                    // By its name in the XAML (Toc), in any interface language - "Outline" is hp's 大纲.
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "Toc"),
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "Outline")))
                .Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault(e => { var r = e.Current.BoundingRectangle; return r.Width > 0 && r.Left >= wide.Value.Left - 1 && r.Right <= wide.Value.Right + 1; });
            notes.Add($"widened: pane {wide}; its Outline tab {outlineTab?.Current.BoundingRectangle}");
            Check(outlineTab != null, "the pane's content is in the pane after the resize (its Outline tab there)");
            await Click(window, outlineTab!);
            await Task.Delay(800);
            // Landed: the pane's page is the outline, its heading listed in the pane (the tab does not write the
            // SidePaneIndex setting, which only says which page to open).
            var listed = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "PS01 heading"))
                .Cast<System.Windows.Automation.AutomationElement>().Any(e => { var r = e.Current.BoundingRectangle; return r.Width > 0 && r.Left >= wide!.Value.Left - 1 && r.Right <= wide.Value.Right + 1; });
            Check(listed, "and a click on it lands (the pane shows the outline, the heading in it)");

            await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false });
            await Task.Delay(1200);
            var back = Find("NavigationView")?.Current.BoundingRectangle;
            notes.Add($"off: pane {back}");
            Check(back != null && back.Value.Right < middle, "off, the side pane is on the left again");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "SidePaneOnRight", value = false }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SidePaneWidth", value = widthBefore }); } catch { }
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = false } }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // ---- helpers over the API ----

    private static string Fixture(string name, string text)
    {
        var path = Path.Combine(fixtures, name);
        File.WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text));
        return path;
    }

    private static string Disk(string path) => new UTF8Encoding(false).GetString(File.ReadAllBytes(path));

    private static string Lines(string? text) => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    private static string RunHidden(string file, string arguments, int timeoutMs = 30000)
    {
        using var p = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var output = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs)) { try { p.Kill(true); } catch { } }
        return output.Result + error.Result;
    }

    private static async Task<string> Open(Client c, string path) => (string)(await c.Call("document.open", new { path, reveal = "document" }))["documentId"]!;

    private static async Task<JToken> Get(Client c, string id) => await c.Call("document.get", new { documentId = id, consistency = "latest", include = new[] { "text" } });

    private static async Task<long> Revision(Client c, string id) => (long)(await c.Call("document.get", new { documentId = id, consistency = "latest" }))["revision"]!;

    /// <summary>
    /// A case's clean-up of its own documents: each closed whatever it holds, its changes let go and nothing asked
    /// (test.document.discard; the window's only one makes way for a new empty one). document.close refuses a document
    /// with unsaved changes - edited, or untitled with text - and has no "discard" (the cases called it with one): those
    /// stayed open for the cases after (DS02 met MK05's untitled document, and KU01-KU04 noted "could not be closed"). One
    /// gone already, or never made (null), is nothing to do; any other failure is a note, never the case's.
    /// </summary>
    private static async Task Discard(Client c, List<string> notes, params string?[] documentIds)
    {
        foreach (var id in documentIds.OfType<string>().Where(d => d.Length > 0).Distinct())
        {
            try { await c.Call("test.document.discard", new { documentId = id }); }
            catch (JsonRpcRemoteException e) when ((string?)e.ErrorData?["kind"] == "document_not_found") { }
            catch (Exception e) { notes.Add($"clean-up: {id[..Math.Min(6, id.Length)]} not let go: {e.Message.Split('\n')[0]}"); }
        }
    }

    // ---- cases ----

    private static async Task S0(List<string> notes)
    {
        using var c = await Session("e2e S0");
        var path = Fixture("s0.md", "# S0\n\nalpha\n");
        var id = await Open(c, path);
        var doc = await Get(c, id);
        Check((string)doc["text"]! == "# S0\n\nalpha\n", "the opened text is the file's text");
        var r = (long)doc["revision"]!;
        var written = await c.Call("document.replace", new { documentId = id, baseRevision = r, text = "# S0\n\nalpha written\n", reveal = "document" });
        Check((long)written["revision"]! == r + 1, $"the write advanced the revision ({written["revision"]} after {r})");
        notes.Add($"normalization {written["normalization"]?["pendingNormalization"]}");
        Check((string)(await Get(c, id))["text"]! == "# S0\n\nalpha written\n", "latest read returns exactly what was written");
        Check(await c.ErrorCode("document.replace", new { documentId = id, baseRevision = r, text = "stale\n" }) == -32012, "a stale base revision is a revision_conflict");
        await c.Call("document.save", new { documentId = id, baseRevision = r + 1 });
        Check(Disk(path) == "# S0\n\nalpha written\n", "the file holds exactly the saved revision");
        // Saving goes through a hidden, temporary-marked temp file renamed over the target: the target must not keep
        // those marks (1.2.27-1.2.30 left every saved file hidden, and sync clients skip such files).
        var attributes = File.GetAttributes(path);
        Check((attributes & (FileAttributes.Hidden | FileAttributes.Temporary)) == 0, $"the saved file is neither hidden nor temporary ({attributes})");
        Check(WindowTitle().Contains("AUTOMATION TEST HOST"), $"the title marks the test host ({WindowTitle()})");
    }

    private static async Task S1(List<string> notes)
    {
        using var c = await Session("e2e S1");
        var id = await Open(c, Fixture("s1.md", "# S1\n\nbefore\n"));
        await c.Call("document.focus", new { documentId = id });
        var before = await Get(c, id);
        await TypeInto(c, id, "Q");
        await WaitForPage(c, id, t => t.Contains('Q'), "the keystroke");
        var after = await Get(c, id);
        var text = (string)after["text"]!;
        Check(text.Contains('Q') && text.StartsWith("# S1\n\nbefore"), $"the keystroke is in the text, the rest intact ({JsonConvert.SerializeObject(text)})");
        Check(!(bool)after["saved"]!, "the keystroke leaves the document unsaved");
        Check((long)after["revision"]! > (long)before["revision"]!, "the keystroke advanced the revision");
    }

    private static async Task R01(List<string> notes)
    {
        using var writer = await Session("e2e R01 writer");
        using var driver = await Session("e2e R01 driver");
        var pathA = Fixture("r01-a.md", "# A\n\nalpha\n");
        var pathB = Fixture("r01-b.md", "# B\n\nbeta\n");
        var b = await Open(driver, pathB);
        var a = await Open(driver, pathA);
        var rA = await Revision(driver, a);
        var barrier = (string)(await driver.Call("test.barrier.arm", new { point = EditBarrierPoints.BeforeFlushReply, documentId = a }))["barrierId"]!;
        var write = writer.Call("document.replace", new { documentId = a, baseRevision = rA, text = "# A\n\nalpha by API\n", save = true });
        var hit = await driver.Call("test.barrier.waitHit", new { barrierId = barrier, timeoutMs = 20000 });
        Check((bool)hit["hit"]!, "the write reached the barrier after its flush");
        await driver.Call("document.focus", new { documentId = b }); // the reader switches to B meanwhile
        await driver.Call("test.barrier.release", new { barrierId = barrier });
        string outcome;
        try { var result = await write; outcome = $"committed r{result["revision"]} saved={result["saved"]}"; }
        catch (JsonRpcRemoteException e) { outcome = $"refused {e.ErrorData?["kind"]}"; }
        notes.Add(outcome);
        Check(Disk(pathB) == "# B\n\nbeta\n", "B's file is untouched");
        var diskA = Disk(pathA);
        Check(diskA == "# A\n\nalpha\n" || diskA == "# A\n\nalpha by API\n", $"A's file is either the old text or the written revision ({JsonConvert.SerializeObject(diskA)})");
        Check((string)(await Get(driver, b))["text"]! == "# B\n\nbeta\n", "B's text in the window is untouched");
    }

    private static async Task R02(List<string> notes)
    {
        using var c = await Session("e2e R02");
        var a = await Open(c, Fixture("r02-a.md", "# A\n\none\n"));
        var b = await Open(c, Fixture("r02-b.md", "# B\n\ntwo\n"));
        await c.Call("document.replace", new { documentId = a, baseRevision = await Revision(c, a), text = "# A\n\none edited\n", reveal = "document" });
        await c.Call("document.replace", new { documentId = b, baseRevision = await Revision(c, b), text = "# B\n\ntwo edited\n", reveal = "document" });
        await c.Call("document.undo", new { documentId = a, baseRevision = await Revision(c, a), reveal = "document" });
        Check((string)(await Get(c, a))["text"]! == "# A\n\none\n", "undo in A restores A");
        Check((string)(await Get(c, b))["text"]! == "# B\n\ntwo edited\n", "B is not touched by A's undo");
        await c.Call("document.undo", new { documentId = b, baseRevision = await Revision(c, b), reveal = "document" });
        Check((string)(await Get(c, b))["text"]! == "# B\n\ntwo\n", "undo in B restores B");
        await c.Call("document.redo", new { documentId = a, baseRevision = await Revision(c, a), reveal = "document" });
        Check((string)(await Get(c, a))["text"]! == "# A\n\none edited\n", "redo in A brings A's edit back");
        Check((string)(await Get(c, b))["text"]! == "# B\n\ntwo\n", "B is not touched by A's redo");
    }

    private static async Task R03(List<string> notes)
    {
        using var writer = await Session("e2e R03 writer");
        using var driver = await Session("e2e R03 driver");
        var path = Fixture("r03.md", "# R03\n\nstart\n");
        var id = await Open(driver, path);
        await driver.Call("document.focus", new { documentId = id });
        var r = await Revision(driver, id);
        var barrier = (string)(await driver.Call("test.barrier.arm", new { point = EditBarrierPoints.AfterEditorMutationBeforeReport, documentId = id }))["barrierId"]!;
        var write = writer.Call("document.replace", new { documentId = id, baseRevision = r, text = "# R03\n\nwritten\n", save = true });
        Check((bool)(await driver.Call("test.barrier.waitHit", new { barrierId = barrier, timeoutMs = 20000 }))["hit"]!, "the write reached the barrier with the page already changed");
        await TypeIntoWindow(driver, (string)(await driver.Call("document.get", new { documentId = id, consistency = "snapshot" }))["windowId"]!, "Z"); // the reader's keystroke on top of the write, while the host has not committed it
        await WaitForPage(driver, id, t => t.Contains('Z'), "the keystroke");
        await driver.Call("test.barrier.release", new { barrierId = barrier });
        var result = await write;
        var saved = Disk(path);
        notes.Add($"write r{result["revision"]} saved={result["saved"]}");
        Check(saved == "# R03\n\nwritten\n", $"the file holds exactly the written revision ({JsonConvert.SerializeObject(saved)})");
        var now = await Get(driver, id);
        Check(((string)now["text"]!).Contains('Z'), "the keystroke is not lost");
        Check((long)now["revision"]! > (long)result["revision"]!, "the keystroke is a later revision than the write");
        Check(!(bool)now["saved"]!, "the keystroke leaves the document unsaved");
    }

    /// <summary>
    /// settings.set as a client should do it: against the revision just read, again after a conflict. The revision also
    /// advances when the app stores a window's placement (a moved or resized window), so a conflict can come from that.
    /// </summary>
    private static async Task<long> SetSetting(Client c, string key, JToken value)
    {
        for (var attempt = 0; ; attempt++)
        {
            var revision = (long)(await c.Call("settings.get", new { keys = new[] { key } }))["settingsRevision"]!;
            try { return (long)(await c.Call("settings.set", new { key, value, baseSettingsRevision = revision }))["settingsRevision"]!; }
            catch (JsonRpcRemoteException e) when ((string?)e.ErrorData?["kind"] == "revision_conflict" && attempt < 3) { }
        }
    }

    private static async Task S3(List<string> notes)
    {
        using var c = await Session("e2e S3");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var keys = new[] { "ui.language", "editor.tabSize", "appearance.compactMode", "status.wordCount" };
        var got = await c.Call("settings.get", new { keys });
        var original = (JObject)got["values"]!;
        var revision = (long)got["settingsRevision"]!;
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        async Task Set(string key, JToken value) => revision = await SetSetting(c, key, value);
        async Task<string> Menu() => string.Join(" ", ((JArray)(await c.Call("test.window.menuTitles", new { windowId }))["titles"]!).Select(t => (string)t!));
        string? menuBefore = null;
        try
        {
            var language = (string)original["ui.language"]! == "ja" ? "en" : "ja";
            menuBefore = await Menu();
            await Set("ui.language", language);
            Check((string)(await Setting("Language"))! == language, $"the window's language is {language}");
            // The menu bar follows without a restart (it kept the old language when the change came through the API).
            string menuAfter = menuBefore;
            for (var i = 0; i < 40 && (menuAfter == menuBefore || menuAfter == ""); i++) { await Task.Delay(250); try { menuAfter = await Menu(); } catch (JsonRpcRemoteException) { } }
            notes.Add($"menu: {menuBefore} -> {menuAfter}");
            Check(menuAfter != menuBefore && menuAfter != "", $"the menu bar follows the language ({menuBefore} -> {menuAfter})");
            // All of them: the menus made again left Help out.
            Check(menuAfter.Split(' ').Length == menuBefore.Split(' ').Length, $"the menu bar keeps its {menuBefore.Split(' ').Length} menus ({menuBefore} -> {menuAfter})");
            // So does the status bar: its save state stayed in the language it was built in ("已保存" in an English window).
            async Task<string> Status() => string.Join(" | ", ((JArray)(await c.Call("test.window.statusTexts", new { windowId }))["texts"]!).Select(t => (string)t!));
            // Saved or not, in the new language.
            var states = language == "ja" ? new[] { "保存済み", "未保存", "自動保存を一時停止中" } : new[] { "Saved", "Not saved", "Auto-save paused" };
            var status = "";
            for (var i = 0; i < 40 && !states.Any(status.Split(" | ").Contains); i++) { await Task.Delay(250); try { status = await Status(); } catch (JsonRpcRemoteException) { } }
            notes.Add("status bar: " + status);
            Check(states.Any(status.Split(" | ").Contains), $"the status bar follows the language: its save state is in {language} ({status})");
            // Menus made again in source mode still follow it: the language is changed back while the window is in source
            // mode, and Paragraph and Format stay hidden; back in visual mode all six are there.
            async Task<int> MenuCount() => ((JArray)(await c.Call("test.window.menuTitles", new { windowId }))["titles"]!).Count;
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Set("ui.language", original["ui.language"]!);
            var menuBack = "";
            // In source mode the bar shows four of the six titles: "back" is no longer the other language's menu.
            for (var i = 0; i < 40 && (menuBack == menuAfter || menuBack == ""); i++) { await Task.Delay(250); try { menuBack = await Menu(); } catch (JsonRpcRemoteException) { } }
            var inSource = await MenuCount();
            await c.Call("window.setView", new { windowId, mode = "visual" });
            var inVisual = 0;
            // Help included: the counts were 3 and 5 while the menus made again left it out.
            for (var i = 0; i < 20 && inVisual != 6; i++) { await Task.Delay(150); inVisual = await MenuCount(); }
            Check(menuBack != menuAfter && menuBack != "" && inSource == 4 && inVisual == 6,
                $"menus made again in source mode: {inSource} shown ({menuBack}); in visual mode {inVisual}");
            var tab = (int)original["editor.tabSize"]! == 2 ? 4 : 2;
            await Set("editor.tabSize", tab);
            Check((int)await Setting("TabSize") == tab, $"tab size {tab}");
            var compact = !(bool)original["appearance.compactMode"]!;
            await Set("appearance.compactMode", compact);
            Check((bool)await Setting("AppCompactMode") == compact, $"compact mode {compact}");
            await Set("status.wordCount", "characters");
            Check((int)await Setting("WordCountMethod") == 0, "word count by characters");
            // Valid in the catalog (the Uno edition has them), refused by this edition after the revision check.
            async Task<long> Current() => (long)(await c.Call("settings.get", new { keys = new[] { "ui.language" } }))["settingsRevision"]!;
            Check(await c.ErrorKind("settings.set", new { key = "status.wordCount", value = "paragraphs", baseSettingsRevision = await Current() }) == "setting_invalid",
                "paragraphs is not a word count this edition has");
            Check(await c.ErrorKind("settings.set", new { key = "markdown.listIndentation", value = "tab", baseSettingsRevision = await Current() }) == "setting_invalid",
                "tab is not a list indentation this edition has");
            var described = (JArray)(await c.Call("settings.describe"))["settings"]!;
            notes.Add($"{described.Count} settings described; language {language}, tab {tab}, compact {compact}");
        }
        finally
        {
            foreach (var key in keys) await Set(key, original[key]!);
            // The language put back rebuilds the main page and reloads the editor page once more: the case ends only when
            // that is done, or the next case starts on a page about to go (a write to it was refused, editor_not_ready).
            if (menuBefore != null)
            {
                var menu = "";
                for (var i = 0; i < 40 && menu != menuBefore; i++) { await Task.Delay(250); try { menu = await Menu(); } catch (JsonRpcRemoteException) { } }
                var active = (string?)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"];
                if (active != null) await c.Call("document.get", new { documentId = active, consistency = "latest" });
            }
        }
        var back = (JObject)(await c.Call("settings.get", new { keys }))["values"]!;
        Check(JToken.DeepEquals(back, original), $"every setting is back ({back.ToString(Formatting.None)})");
    }

    private static async Task V01(List<string> notes)
    {
        using var c = await Session("e2e V01");
        using var writer = await Session("e2e V01 writer");
        using var viewer = await Session("e2e V01 viewer");
        const string text = "# V01\n\n## One\n\nfirst\n\n## Two\n\nsecond\n";
        var id = await Open(c, Fixture("v01.md", text));
        await c.Call("document.focus", new { documentId = id });
        var windowId = await WindowIdOf(c, id);
        // Mode, side pane, status bar and bounds are the window's own state, not settings a client can set: changing them
        // (and the placement the window then saves) leaves settingsRevision as it was.
        var settingsBefore = (long)(await c.Call("settings.get", new { keys = new[] { "editor.fontSize" } }))["settingsRevision"]!;
        var window = await WindowOf(windowId, c);
        var before = await c.Call("window.getView", new { windowId });
        var revision = await Revision(c, id);
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        try
        {
            ShowWindow(window, 3); // SW_MAXIMIZE: bounds restore the window first
            await Task.Delay(300);
            var v = await c.Call("window.setView", new { windowId, mode = "source", sidePane = new { open = true, page = "outline" }, bounds = new { x = 60, y = 50, width = 1100, height = 720 } });
            Check((string)v["mode"]! == "source" && (bool)v["sidePane"]!["open"]! && (string)v["sidePane"]!["page"]! == "outline", $"the reply is the new view ({v.ToString(Formatting.None)})");
            Check(!(bool)v["maximized"]!, "the maximized window was restored");
            GetWindowRect(window, out var rect);
            Check(rect.Left == 60 && rect.Top == 50 && rect.Right - rect.Left == 1100 && rect.Bottom - rect.Top == 720,
                $"the window is at 60,50 1100x720 ({rect.Left},{rect.Top} {rect.Right - rect.Left}x{rect.Bottom - rect.Top})");
            Check((bool)await Setting("SourceCode") && (bool)await Setting("SidePaneOpen") && (int)await Setting("SidePaneIndex") == 1, "the window's settings say source mode with the outline");
            Check(await WaitForPage(c, id, t => t == text, "source mode") == text, "source mode shows the text");

            v = await c.Call("window.setView", new { windowId, mode = "reading", sidePane = new { open = false } });
            Check((string)v["mode"]! == "reading" && (bool)await Setting("ReadOnly") && !(bool)await Setting("SourceCode"), "reading mode, source mode off");
            Check(!(bool)v["sidePane"]!["open"]!, "the side pane is closed");
            Check(await Revision(c, id) == revision, "no revision from a view change");

            // A mode switch waits for an automation write that is under way in the window's active document.
            const string written = "# V01\n\nwritten while the view waits\n";
            await c.Call("window.setView", new { windowId, mode = "visual" });
            var (write, barrier) = await HoldAfterApply(writer, c, id, written);
            var view = viewer.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(700);
            Check(!view.IsCompleted, "the mode switch waits while the write is held");
            await c.Call("test.barrier.release", new { barrierId = barrier });
            var outcome = await Outcome(write);
            Check(outcome.StartsWith("committed"), $"the write commits ({outcome})");
            Check((string)(await view)["mode"]! == "source", "then the mode switches");
            Check(await WaitForPage(c, id, t => t == written, "source mode after the write") == written, "source mode shows the write");
            Check(await c.ErrorKind("window.setView", new { windowId, bounds = new { width = 100 } }) == "invalid_params", "a 100 pixel wide window is refused");
            notes.Add(outcome);
        }
        finally
        {
            var b = before["bounds"]!;
            await c.Call("window.setView", new
            {
                windowId, mode = (string)before["mode"]!, sidePane = new { open = (bool)before["sidePane"]!["open"]!, page = (string)before["sidePane"]!["page"]! },
                statusBar = (bool)before["statusBar"]!, bounds = new { x = (int)b["x"]!, y = (int)b["y"]!, width = (int)b["width"]!, height = (int)b["height"]! },
            });
        }
        // The window saves its placement a moment after a move or resize.
        await Task.Delay(3000);
        var settingsAfter = (long)(await c.Call("settings.get", new { keys = new[] { "editor.fontSize" } }))["settingsRevision"]!;
        notes.Add($"settings revision {settingsBefore} -> {settingsAfter} across the view changes");
        Check(settingsAfter == settingsBefore, "view changes and the saved window placement leave settingsRevision as it was");
    }

    private static async Task B01(List<string> notes)
    {
        using var c = await Session("e2e B01");
        var first = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var second = (string)(await c.Call("test.window.open"))["windowId"]!;
        async Task<JToken> Value(string window, string name) => (await c.Call("test.settings.get", new { windowId = window, name }))["value"]!;
        async Task Until(string window, string name, Func<JToken, bool> ok, string what)
        {
            for (var i = 0; i < 100; i++) { if (ok(await Value(window, name))) return; await Task.Delay(50); }
            throw new CaseFailed($"{what} (still {await Value(window, name)})");
        }
        var font = (double)await Value(first, "FontSize") == 21 ? 19.0 : 21.0;
        await c.Call("test.settings.set", new { windowId = first, name = "FontSize", value = font });
        await Until(second, "FontSize", v => (double)v == font, $"the second window follows the first window's font size {font}");
        await c.Call("test.settings.set", new { windowId = second, name = "TextDirection", value = "rtl" });
        await Until(first, "TextDirection", v => (string)v! == "rtl", "the first window follows the second window's text direction");
        await c.Call("test.settings.set", new { windowId = second, name = "TextDirection", value = "auto" });
        await Until(first, "TextDirection", v => (string)v! == "auto", "and back");
        // Window-local: switching one window to source mode must not switch the other.
        var sourceBefore = (bool)await Value(second, "SourceCode");
        await c.Call("test.settings.set", new { windowId = first, name = "SourceCode", value = !sourceBefore });
        await Until(first, "SourceCode", v => (bool)v == !sourceBefore, "the first window's own mode changes");
        await c.Call("window.list"); // a round trip through both windows' queues after the change
        Check((bool)await Value(second, "SourceCode") == sourceBefore, "the second window keeps its mode");
        await c.Call("test.settings.set", new { windowId = first, name = "SourceCode", value = sourceBefore });
        notes.Add($"font {font}, text direction rtl/auto, source mode stayed per window");
    }

    private static async Task S2(List<string> notes)
    {
        using var c = await Session("e2e S2");
        var windows = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList();
        var got = await c.Call("settings.get", new { keys = new[] { "editor.fontSize" } });
        var revision = (long)got["settingsRevision"]!;
        var font = (int)got["values"]!["editor.fontSize"]! == 23 ? 24 : 23;
        var set = await c.Call("settings.set", new { key = "editor.fontSize", value = font, baseSettingsRevision = revision });
        Check((long)set["settingsRevision"]! > revision, "the settings revision advanced");
        foreach (var window in windows)
            Check((double)(await c.Call("test.settings.get", new { windowId = window, name = "FontSize" }))["value"]! == font, $"window {window[..7]} has font size {font}");
        foreach (var window in windows)
        {
            // The editor page itself is drawn with it, not only the host's setting.
            string? drawn = null;
            for (var i = 0; i < 100 && drawn != $"{font}px"; i++)
            {
                try { drawn = (string?)(await c.Call("test.editor.style", new { windowId = window }))["fontSize"]; }
                catch (JsonRpcRemoteException e) { drawn = "error: " + e.Message; }
                if (drawn != $"{font}px") await Task.Delay(50);
            }
            Check(drawn == $"{font}px", $"window {window[..7]} ({windows.IndexOf(window) + 1} of {windows.Count})'s editor page is drawn at {font}px ({drawn})");
        }
        // The other exposed keys reach the pages too: line height, text direction; the theme reaches every window.
        var rev = (long)(await c.Call("settings.get"))["settingsRevision"]!;
        rev = (long)(await c.Call("settings.set", new { key = "editor.lineHeight", value = 1.83, baseSettingsRevision = rev }))["settingsRevision"]!;
        rev = (long)(await c.Call("settings.set", new { key = "editor.textDirection", value = "rtl", baseSettingsRevision = rev }))["settingsRevision"]!;
        foreach (var window in windows)
        {
            JToken? style = null;
            for (var i = 0; i < 100; i++)
            {
                try { style = await c.Call("test.editor.style", new { windowId = window }); } catch (JsonRpcRemoteException) { }
                if ((string?)style?["direction"] == "rtl" && Math.Abs(double.Parse(((string)style!["lineHeight"]!).Replace("px", ""), System.Globalization.CultureInfo.InvariantCulture) - font * 1.8) < 0.6) break;
                await Task.Delay(50);
            }
            Check((string?)style?["direction"] == "rtl", $"window {window[..7]}'s page is right-to-left ({style})");
            Check(style != null && Math.Abs(double.Parse(((string)style["lineHeight"]!).Replace("px", ""), System.Globalization.CultureInfo.InvariantCulture) - font * 1.8) < 0.6, $"window {window[..7]}'s page line height is {font}*1.8 (1.83 rounded) ({style})");
        }
        rev = (long)(await c.Call("settings.set", new { key = "editor.textDirection", value = "auto", baseSettingsRevision = rev }))["settingsRevision"]!;
        rev = (long)(await c.Call("settings.set", new { key = "editor.lineHeight", value = 1.6, baseSettingsRevision = rev }))["settingsRevision"]!;
        rev = (long)(await c.Call("settings.set", new { key = "appearance.theme", value = new { kind = "builtIn", id = "dark" }, baseSettingsRevision = rev }))["settingsRevision"]!;
        foreach (var window in windows)
            Check((int)(await c.Call("test.settings.get", new { windowId = window, name = "AppTheme" }))["value"]! == 2, $"window {window[..7]} uses the dark theme");
        Check((string)(await c.Call("settings.get", new { keys = new[] { "appearance.theme" } }))["values"]!["appearance.theme"]!["id"]! == "dark", "settings.get reads the theme back");
        await c.Call("settings.set", new { key = "appearance.theme", value = new { kind = "builtIn", id = "system" }, baseSettingsRevision = rev });
        var file = JObject.Parse(File.ReadAllText(Path.Combine(testRoot, "data", "Settings.json")));
        Check((double)file["FontSize"]! == font, $"Settings.json holds {font} ({file["FontSize"]})");
        Check((int)(await c.Call("settings.get", new { keys = new[] { "editor.fontSize" } }))["values"]!["editor.fontSize"]! == font, "settings.get reads it back");
        Check(await c.ErrorCode("settings.set", new { key = "editor.fontSize", value = 12, baseSettingsRevision = revision }) == -32012, "a stale settings revision is refused");
        Check(await c.ErrorCode("settings.set", new { key = "SourceCode", value = true, baseSettingsRevision = (long)set["settingsRevision"]! }) == -32020, "a window mode is not an external setting");
        // Leave the windows as they were: a later case that clicks and types into a page (F01) found it re-laid out
        // under a font size nobody put back, and its keystroke went elsewhere.
        var original = (int)got["values"]!["editor.fontSize"]!;
        await SetSetting(c, "editor.fontSize", original);
        foreach (var window in windows)
        {
            string? drawn = null;
            for (var i = 0; i < 100 && drawn != $"{original}px"; i++)
            {
                try { drawn = (string?)(await c.Call("test.editor.style", new { windowId = window }))["fontSize"]; } catch (JsonRpcRemoteException) { }
                if (drawn != $"{original}px") await Task.Delay(50);
            }
        }
        notes.Add($"{windows.Count} window(s), font {font}, back to {original}");
    }

    private static async Task B02(List<string> notes)
    {
        using var c = await Session("e2e B02");
        var windows = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList();
        if (windows.Count < 2) windows.Add((string)(await c.Call("test.window.open"))["windowId"]!);
        var settingsWindow = windows[1];
        await c.Call("test.window.navigate", new { windowId = settingsWindow, route = "Settings/Editor" });
        try
        {
            var got = await c.Call("settings.get", new { keys = new[] { "editor.fontSize" } });
            var before = (int)got["values"]!["editor.fontSize"]!;
            var windowHandle = WindowOf(settingsWindow, c);
            await WaitForNumberBox(await windowHandle, before, notes, "the settings page shows the current size");
            var font = before == 25 ? 26 : 25;
            await SetSetting(c, "editor.fontSize", font);
            await WaitForNumberBox(await windowHandle, font, notes, "the open settings page follows a change made elsewhere");
            await SetSetting(c, "editor.fontSize", before);
        }
        finally
        {
            await c.Call("test.window.navigate", new { windowId = settingsWindow, route = "Main" });
        }
    }

    private static async Task<IntPtr> WindowOf(string windowId, Client c) =>
        new IntPtr((long)(await c.Call("test.window.handle", new { windowId }))["hwnd"]!);

    /// <summary>
    /// The entries View > Theme shows on screen, read the way a screen reader reads them: each menu of the menu bar is
    /// opened until the one holding the theme submenu (automation id ThemeSubMenu), which is opened too; then every
    /// menu is closed again.
    /// </summary>
    private static async Task<List<string>> ShownThemeMenu(IntPtr window)
    {
        var root = System.Windows.Automation.AutomationElement.FromHandle(window);
        var menuItem = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuItem);
        var bar = Deep.First(root, new System.Windows.Automation.AndCondition(
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuBar),
            // Not the window's system menu bar (one item, System), which a WinUI 3 window also shows.
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.FrameworkIdProperty, "XAML")))
            ?? throw new CaseFailed("no menu bar in the window");
        var seen = new List<string>();
        try
        {
            foreach (System.Windows.Automation.AutomationElement top in bar.FindAll(System.Windows.Automation.TreeScope.Children, menuItem))
            {
                if (!top.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern, out var topPattern)) { seen.Add(top.Current.Name + " (no expand)"); continue; }
                ((System.Windows.Automation.ExpandCollapsePattern)topPattern).Expand();
                await Task.Delay(400);
                var sub = Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "ThemeSubMenu"));
                seen.Add($"{top.Current.Name}: {((System.Windows.Automation.ExpandCollapsePattern)topPattern).Current.ExpandCollapseState}, {Deep.All(root, menuItem).Count} items");
                if (sub == null)
                {
                    ((System.Windows.Automation.ExpandCollapsePattern)topPattern).Collapse();
                    // A closed menu hands the keyboard back to the editor a moment later (MenuFocus): opened before
                    // that, the next menu was closed again by it.
                    await Task.Delay(700);
                    continue;
                }
                ((System.Windows.Automation.ExpandCollapsePattern)sub.GetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern)).Expand();
                await Task.Delay(500);
                var names = new List<string>();
                foreach (System.Windows.Automation.AutomationElement item in Deep.All(root, menuItem))
                    names.Add(item.Current.Name);
                return names;
            }
            throw new CaseFailed("no menu holds the theme submenu; opened " + string.Join(" | ", seen));
        }
        finally
        {
            for (var i = 0; i < 3; i++) { Send(Key(0x1B, false), Key(0x1B, true)); await Task.Delay(150); }
        }
    }

    private static async Task WaitForNumberBox(IntPtr window, int expected, List<string> notes, string what)
    {
        string seen = "";
        for (var i = 0; i < 80; i++)
        {
            try
            {
                var root = System.Windows.Automation.AutomationElement.FromHandle(window);
                var edits = Deep.All(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Edit));
                var values = new List<string>();
                foreach (System.Windows.Automation.AutomationElement edit in edits)
                    if (edit.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out var pattern))
                        values.Add(((System.Windows.Automation.ValuePattern)pattern).Current.Value);
                seen = string.Join(" | ", values);
                if (values.Any(v => new string(v.TakeWhile(char.IsDigit).ToArray()) == expected.ToString())) { notes.Add($"{what}: {seen}"); return; }
            }
            catch (Exception e) { seen = e.Message; }
            await Task.Delay(100);
        }
        throw new CaseFailed($"{what}: expected {expected}, the page shows [{seen}]");
    }

    // What the editor page holds - focus, the caret's block - for failure messages.
    private const string PageStateScript = @"(() => {
        const s = getSelection(); const n = s && s.anchorNode; const e = n && (n.nodeType === 1 ? n : n.parentElement);
        const blk = e && e.closest('[id^=""ag-""]');
        return { hasFocus: document.hasFocus(), active: document.activeElement && (document.activeElement.id || document.activeElement.tagName), caret: blk && blk.id, editor: !!window.__typedownMuya };
    })()";

    /// <summary>A full dump of the test host (dotnet-dump, where installed) next to the screenshots; why not, otherwise.</summary>
    private static string HangDump(string label)
    {
        try
        {
            var tool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet", "tools", "dotnet-dump.exe");
            if (!File.Exists(tool)) return "no dotnet-dump";
            var file = Path.Combine(outputDir, label + ".dmp");
            using var dump = Process.Start(new ProcessStartInfo(tool, $"collect -p {hostPid} --type Full -o \"{file}\"") { UseShellExecute = false, CreateNoWindow = true })!;
            return dump.WaitForExit(180000) && File.Exists(file) ? file : "dump failed";
        }
        catch (Exception e)
        {
            return "dump failed: " + e.Message;
        }
    }

    private static async Task D01(List<string> notes)
    {
        using var c = await Session("e2e D01");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var result = await c.Call("test.dispatcher.stress", new { windowId, threads = 8, posts = 1000 });
        notes.Add(result.ToString(Formatting.None));
        Check((long)result["ran"]! == (long)result["posted"]!, $"every posted callback ran ({result["ran"]} of {result["posted"]})");
    }

    private static async Task<string> PageState(Client c, string windowId)
    {
        try { return (await c.Call("test.editor.eval", new { windowId, script = PageStateScript }))["result"]!.ToString(Formatting.None); }
        catch (Exception e) { return "no state: " + e.Message; }
    }

    private static async Task N01(List<string> notes)
    {
        using var c = await Session("e2e N01");
        const string text = "---\ntitle: kept\n---\n\n# N01\n\nbody\n";
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        for (var round = 0; round < 4; round++)
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings/Editor" });
            await Task.Delay(800);
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            var id = await Open(c, Fixture($"n01-{round}.md", "# N01\n"));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var kind = await c.ErrorKind("document.get", new { documentId = id, consistency = "latest" });
            Check(kind == null, $"round {round}: the first latest read after returning from the settings page succeeds ({kind} after {clock.ElapsedMilliseconds} ms; page {await PageState(c, windowId)})");
            await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text });
            Check((string)(await Get(c, id))["text"]! == text, $"round {round}: the write is the text");
            notes.Add($"round {round}: read in {clock.ElapsedMilliseconds} ms");
        }
    }

    private static async Task K01(List<string> notes)
    {
        using var c = await Session("e2e K01");
        var id = await Open(c, Fixture("k01.md", "# K01\n\nThe end.\n"));
        var windowId = await WindowIdOf(c, id);
        await TypeInto(c, id, "A");
        await WaitForPage(c, id, t => t.Contains('A'), "the first keystroke");
        // Another program changes the font size and the line height while the reader has the keyboard.
        using (var other = await Session("e2e K01 settings"))
        {
            var font = (int)(await other.Call("settings.get", new { keys = new[] { "editor.fontSize" } }))["values"]!["editor.fontSize"]!;
            await SetSetting(other, "editor.fontSize", font + 1);
            await Task.Delay(500);
            await SetSetting(other, "editor.fontSize", font);
            await Task.Delay(500);
        }
        var state = await PageState(c, windowId);
        // No new focus from the host: the keys go wherever the page's own focus is, as they do for the reader.
        Send(Key(0x11, false), Key(0x23, false), Key(0x23, true), Key(0x11, true));
        var inputs = new[] { new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = 'B', dwFlags = 0x0004 } } }, new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = 'B', dwFlags = 0x0006 } } } };
        SendInput(2, inputs, Marshal.SizeOf<INPUT>());
        string? text = null;
        for (var i = 0; i < 40 && text?.Contains('B') != true; i++) { await Task.Delay(100); text = (string?)(await c.Call("test.editor.pageText", new { documentId = id }))["text"]; }
        Check(text?.Contains('B') == true, $"the keystroke after the font change reached the page (page after the change: {state}; text {JsonConvert.SerializeObject(text)})");
        notes.Add("page after the change: " + state);
    }

    // Ctrl+, opens the settings and Ctrl+, closes them: the reader is back where they were, caret and keyboard. Closing
    // the settings builds the main page again and reloads the editor page; the caret came back from the per-file memory
    // only (or not at all), and the keyboard was not given back.
    private static Task K02(List<string> notes) => SettingsRoundTrip(notes, untitled: false);

    // A window just opened (the app started, a new window) gave the keyboard to nothing: the first letters went nowhere
    // until a click in the text. Only coming back from the settings handed it to the editor.
    private static async Task K04(List<string> notes)
    {
        using var c = await Session("e2e K04");
        var windowId = (string)(await c.Call("test.window.open"))["windowId"]!;
        var window = await WindowOf(windowId, c);
        var id = (string)((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)[0]["documentId"]!;
        try
        {
            await c.Call("document.get", new { documentId = id, consistency = "latest" });
            await Task.Delay(1500);
            // Brought to the front as the system does for a window that opens - no click inside it, no focus call.
            await Activate(window);
            Check(GetForegroundWindow() == window, "the new window is in front");
            TypeChar('Q');
            string? text = null;
            // The window's document asked for anew each time: its untitled document can be replaced as the window settles.
            async Task<string> Current() => (string)((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)[0]["documentId"]!;
            for (var i = 0; i < 30 && text?.Contains('Q') != true; i++)
            {
                await Task.Delay(100);
                try { id = await Current(); text = (string?)(await c.Call("test.editor.pageText", new { documentId = id }))["text"]; } catch (Exception ex) { notes.Add("read: " + ex.Message.Split('\n')[0]); }
            }
            notes.Add("page text: " + JsonConvert.SerializeObject(text) + (text?.Contains('Q') == true ? "" : "; screen: " + Screenshot("k04-no-key")));
            Check(text?.Contains('Q') == true, "a letter typed without a click reaches the new window's document");
        }
        finally
        {
            // The letter undone first: closed with it, the untitled document asked to be saved, and that question stayed on
            // screen over the window the following cases opened their documents in.
            try
            {
                var doc = (string)((JArray)(await c.Call("document.list", new { windowId }))["documents"]!)[0]["documentId"]!;
                for (var i = 0; i < 5 && ((string?)(await Get(c, doc))["text"] ?? "").Contains('Q'); i++)
                    await c.Call("document.undo", new { documentId = doc, baseRevision = await Revision(c, doc), reveal = "document" });
                notes.Add("left with: " + JsonConvert.SerializeObject((string?)(await Get(c, doc))["text"]));
            }
            catch (Exception ex) { notes.Add("undo: " + ex.Message.Split('\n')[0]); }
            PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
            await Task.Delay(1000);
            // Undone, the page can still hold a line break the empty document did not: asked to save, "Don't save" closes
            // it - left open, the question sat over the window the following cases opened their documents in.
            if (IsWindow(window))
            {
                try { notes.Add("asked on closing: " + (await PressDialogButton(c, windowId, DialogButton.Secondary)).Title); } catch (Exception ex) { notes.Add("no question: " + ex.Message.Split('\n')[0]); }
                for (var i = 0; i < 20 && IsWindow(window); i++) await Task.Delay(100);
            }
            Check(!IsWindow(window), "the new window closes (no question about saving left on screen)");
        }
    }

    // A new tab, from the + button or Ctrl+N, and a tab clicked in the strip left the keyboard on the button or the
    // tab: the letters typed next went nowhere until a click in the text.
    private static async Task K05(List<string> notes)
    {
        using var c = await Session("e2e K05");
        var first = await Open(c, Fixture("k05.md", "# K05\n\nText\n"));
        var windowId = await WindowIdOf(c, first);
        var window = await WindowOf(windowId, c);
        async Task<string> Active() => (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;
        async Task<string?> PageHas(string documentId, char ch)
        {
            string? text = null;
            for (var i = 0; i < 30 && text?.Contains(ch) != true; i++) { await Task.Delay(100); text = (string?)(await c.Call("test.editor.pageText", new { documentId }))["text"]; }
            return text;
        }
        void Click(int x, int y) { SetCursorPos(x, y); Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } }); }
        System.Windows.Automation.AutomationElement? Find(string automationId) =>
            Deep.First(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, automationId));
        var created = new List<string>();
        var passed = false;
        try
        {
            await TypeInto(c, first, "A");
            await WaitForPage(c, first, t => t.Contains('A'), "the first letter");

            // Ctrl+N with the caret in the document, as the reader presses it while writing.
            // N with its scan code, Ctrl down first: the page (Chromium) reads the key from the scan code.
            Send(Key(0x11, false));
            await Task.Delay(80);
            Send(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x4E, wScan = 0x31 } } }, new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x4E, wScan = 0x31, dwFlags = 0x0002 } } });
            await Task.Delay(80);
            Send(Key(0x11, true));
            // No wait for the new document: keys typed while it loads are kept for it (HoldInput, TL01). 50 ms, as a quick
            // typist's next key.
            await Task.Delay(50);
            TypeChar('N');
            Check(await Eventually(async () => await Active() != first, 3000), "Ctrl+N made a tab");
            var ctrlN = await Active();
            created.Add(ctrlN);
            var text = await PageHas(ctrlN, 'N');
            notes.Add("after Ctrl+N: " + JsonConvert.SerializeObject(text));
            Check(ctrlN != first && text?.Contains('N') == true, "a letter typed after Ctrl+N reaches the new tab");

            // The + button, clicked.
            var add = Find("AddButton");
            if (add == null)
            {
                var buttons = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button));
                throw new CaseFailed("no + button in the tab strip; buttons: " + string.Join(", ", buttons.Cast<System.Windows.Automation.AutomationElement>().Select(x => $"'{x.Current.Name}'/{x.Current.AutomationId}")));
            }
            var r = add.Current.BoundingRectangle;
            Click((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2));
            await Task.Delay(50);
            TypeChar('P');
            Check(await Eventually(async () => await Active() != ctrlN, 3000), "the + button made a tab");
            var plus = await Active();
            created.Add(plus);
            text = await PageHas(plus, 'P');
            notes.Add("after +: " + JsonConvert.SerializeObject(text));
            Check(plus != ctrlN && text?.Contains('P') == true, "a letter typed after the + button reaches the new tab");

            // The first tab, clicked in the strip.
            var tabs = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.TabItem));
            var tab = tabs.Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault(t => t.Current.Name.Contains("k05")) ?? throw new CaseFailed("no k05 tab in the strip");
            r = tab.Current.BoundingRectangle;
            Click((int)(r.Left + 20), (int)(r.Top + r.Height / 2));
            // A letter the document does not hold already ("Text" has a T).
            await Task.Delay(50);
            TypeChar('J');
            Check(await Eventually(async () => await Active() == first, 3000), "the click switched to the first tab");
            text = await PageHas(first, 'J');
            notes.Add("after the tab click: " + JsonConvert.SerializeObject(text));
            Check(text?.Contains('J') == true, "a letter typed after a tab is clicked reaches its document");
            passed = true;
        }
        finally
        {
            // This case's own documents only, each undone back to what it was saved as and then closed (document.close
            // never asks; it refuses a changed document). Not the window: it can be one an earlier case left open, with
            // documents of that case still changed on purpose, and closing it asked to save them.
            var left = new List<string>();
            foreach (var doc in created.Append(first).Distinct())
            {
                try
                {
                    for (var i = 0; i < 5 && !(bool)(await Get(c, doc))["saved"]!; i++)
                        await c.Call("document.undo", new { documentId = doc, baseRevision = await Revision(c, doc), reveal = "document" });
                    await c.Call("document.close", new { documentId = doc });
                }
                catch (Exception ex) { left.Add(doc); notes.Add("cleanup: " + ex.Message.Split('\n')[0]); }
            }
            if (passed && left.Count > 0) throw new CaseFailed($"this case's documents are all closed at the end ({left.Count} left)");
        }
    }

    // Everywhere the reader leaves the text for a moment - a tab's close button, a menu, the outline, the find bar, a
    // dialog - and comes back to write: the letter typed next must reach the document without a click in it. Each
    // step is tried and recorded; the case fails at the end with the list of those where the letter went nowhere.
    private static async Task K06(List<string> notes)
    {
        using var c = await Session("e2e K06");
        var main = await Open(c, Fixture("k06.md", "# K06\n\n## Two\n\nText\n"));
        var windowId = await WindowIdOf(c, main);
        var window = await WindowOf(windowId, c);
        var failed = new List<string>();
        async Task<string> Active() => (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;
        async Task<string> TextOf(string doc) => (string?)(await Get(c, doc))["text"] ?? "";
        void Click(int x, int y, bool twice = false)
        {
            SetCursorPos(x, y);
            for (var i = 0; i < (twice ? 2 : 1); i++)
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        }
        void ClickElement(System.Windows.Automation.AutomationElement e, bool twice = false)
        {
            var r = e.Current.BoundingRectangle;
            Click((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2), twice);
        }
        System.Windows.Automation.AutomationElement? FindIn(System.Windows.Automation.AutomationElement root, Func<System.Windows.Automation.AutomationElement, bool> match)
        {
            foreach (System.Windows.Automation.AutomationElement e in Deep.All(root, System.Windows.Automation.Condition.TrueCondition))
                try { if (match(e)) return e; } catch (System.Windows.Automation.ElementNotAvailableException) { }
            return null;
        }
        // Anywhere in the test host's windows (menus and dialogs are popups of their own).
        System.Windows.Automation.AutomationElement? FindAnywhere(Func<System.Windows.Automation.AutomationElement, bool> match)
        {
            foreach (System.Windows.Automation.AutomationElement top in System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children,
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ProcessIdProperty, hostPid)))
                if (FindIn(top, match) is { } found) return found;
            return null;
        }
        INPUT Scan(ushort vk, ushort scan, bool up) => new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = up ? 0x0002u : 0u } } };
        // A top menu of the menu bar (0 File ... 4 View, 5 Help), opened with the mouse, and one of its items clicked.
        async Task Menu(int index, string itemId)
        {
            var file = FindIn(System.Windows.Automation.AutomationElement.FromHandle(window), e => e.Current.AutomationId == "MenuBarFileItem") ?? throw new CaseFailed("no File menu");
            var bar = System.Windows.Automation.TreeWalker.ControlViewWalker.GetParent(file);
            var menus = bar.FindAll(System.Windows.Automation.TreeScope.Children, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuItem));
            // View counted from the end (Help is after it): in source mode Paragraph and Format are hidden and the others move up.
            ClickElement(menus[index < 0 ? menus.Count + index : index]);
            System.Windows.Automation.AutomationElement? item = null;
            for (var i = 0; i < 20 && item == null; i++) { await Task.Delay(150); item = FindAnywhere(e => e.Current.AutomationId == itemId && e.Current.ControlType == System.Windows.Automation.ControlType.MenuItem && !e.Current.IsOffscreen); }
            if (item == null) throw new CaseFailed($"no menu item {itemId}");
            await Task.Delay(600); // the menu's opening animation over: a click during it lands on nothing
            var ir = item.Current.BoundingRectangle;
            // The pointer moved onto the item and resting there first, as a hand does: a click with no move before it
            // did not take in the menu's popup.
            int ix = (int)(ir.Left + ir.Width / 2), iy = (int)(ir.Top + ir.Height / 2);
            SetCursorPos(ix - 30, iy);
            for (var i = 1; i <= 6; i++) { await Task.Delay(30); SetCursorPos(ix - 30 + 5 * i, iy); }
            await Task.Delay(300);
            Click(ix, iy);
            await Task.Delay(800);
            if (FindAnywhere(e => e.Current.AutomationId == itemId && e.Current.ControlType == System.Windows.Automation.ControlType.MenuItem && !e.Current.IsOffscreen) is { } still)
            {
                notes.Add($"     {itemId}: the click did not close the menu; toggled instead");
                if (still.TryGetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern, out var toggle)) ((System.Windows.Automation.TogglePattern)toggle).Toggle();
                else ((System.Windows.Automation.InvokePattern)still.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
                // A checkable item toggled that way leaves its menu open: closed with Esc, as a person closes it.
                await Task.Delay(300);
                if (FindAnywhere(e => e.Current.AutomationId == itemId && e.Current.ControlType == System.Windows.Automation.ControlType.MenuItem && !e.Current.IsOffscreen) != null)
                    Send(Scan(0x1B, 0x01, false), Scan(0x1B, 0x01, true));
            }
            await Task.Delay(1200);
        }
        // A menu or popup a failed step left open closed, so it does not take the next step's clicks.
        async Task CloseMenus()
        {
            for (var i = 0; i < 2; i++)
            {
                Send(Scan(0x1B, 0x01, false), Scan(0x1B, 0x01, true));
                await Task.Delay(300);
            }
        }
        async Task Chord(ushort vk, ushort scan)
        {
            Send(Key(0x11, false));
            await Task.Delay(80);
            Send(Scan(vk, scan, false), Scan(vk, scan, true));
            await Task.Delay(80);
            Send(Key(0x11, true));
            await Task.Delay(1200);
        }
        // The letter typed with no click, and whether it reached the document that should have it.
        async Task Probe(string step, char letter, Func<Task<string>> expectedDocument)
        {
            try
            {
                var doc = await expectedDocument();
                TypeChar(letter);
                string text = "";
                for (var i = 0; i < 30 && !text.Contains(letter); i++) { await Task.Delay(100); text = await TextOf(doc); }
                var ok = text.Contains(letter);
                notes.Add($"{(ok ? "ok  " : "FAIL")} {step}");
                if (!ok)
                {
                    failed.Add(step);
                    string page;
                    try { page = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const a = document.activeElement; const s = getSelection(); return { hasFocus: document.hasFocus(), active: a ? a.tagName + '.' + (a.className || '').toString().slice(0, 40) + (a.isContentEditable ? ' editable' : '') : null, ranges: s.rangeCount, anchor: s.anchorNode ? (s.anchorNode.nodeName + ':' + (s.anchorNode.textContent || '').slice(0, 20)) : null } })()" }))["result"]!.ToString(Formatting.None); }
                    catch (Exception ex) { page = ex.Message.Split('\n')[0]; }
                    notes.Add($"     keys went to: {FocusInfo(window)}; page: {page}; screen: {Screenshot("k06-" + letter)}");
                }
            }
            catch (Exception ex)
            {
                failed.Add(step);
                notes.Add($"FAIL {step}: {ex.Message.Split('\n')[0]}");
            }
            await Task.Delay(300);
        }
        async Task Try(string step, Func<Task> action, char letter, Func<Task<string>> expectedDocument)
        {
            await CloseMenus();
            // Each step from the reader writing in the document: the caret in the text, so one step's outcome is not
            // the next one's start.
            try { await c.Call("test.editor.focus", new { windowId }); await Task.Delay(300); } catch { }
            notes.Add($"     before '{step}': {FocusInfo(window)}");
            try { await action(); }
            catch (Exception ex) { failed.Add(step); notes.Add($"FAIL {step} (could not be done): {ex.Message.Split('\n')[0]}"); return; }
            await Probe(step, letter, expectedDocument);
        }

        var second = "";
        try
        {
            // Deep in a run of many cases, a window opened with "reveal" can take a moment to actually become the
            // active tab (one left open by an earlier case, found again rather than a fresh one, say): the view
            // model says it is active before the keyboard is really given to its web view (every other step in this
            // case waits on test.editor.focus first for the same reason - see Try below).
            await Eventually(async () => await Active() == main, 3000);
            try { await c.Call("test.editor.focus", new { windowId }); await Task.Delay(300); } catch { }
            await TypeInto(c, main, "A");
            try { await WaitForPage(c, main, t => t.Contains('A'), "the first letter"); }
            catch (CaseFailed)
            {
                string page;
                try { page = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const a = document.activeElement; const s = getSelection(); return { hasFocus: document.hasFocus(), active: a ? a.tagName + '.' + (a.className || '').toString().slice(0, 40) + (a.isContentEditable ? ' editable' : '') : null, ranges: s.rangeCount, anchor: s.anchorNode ? (s.anchorNode.nodeName + ':' + (s.anchorNode.textContent || '').slice(0, 20)) : null } })()" }))["result"]!.ToString(Formatting.None); }
                catch (Exception pex) { page = pex.Message.Split('\n')[0]; }
                notes.Add($"     the first letter: keys went to: {FocusInfo(window)}; page: {page}");
                throw;
            }

            await Try("a tab closed with its x button", async () =>
            {
                second = await Open(c, Fixture("k06b.md", "# K06b\n"));
                await Task.Delay(1200);
                var tab = FindIn(System.Windows.Automation.AutomationElement.FromHandle(window), e => e.Current.ControlType == System.Windows.Automation.ControlType.TabItem && e.Current.Name.Contains("k06b")) ?? throw new CaseFailed("no k06b tab");
                var close = FindIn(tab, e => e.Current.ControlType == System.Windows.Automation.ControlType.Button) ?? throw new CaseFailed("no close button on the tab");
                ClickElement(close);
                await Task.Delay(1500);
                second = "";
            }, 'Q', () => Task.FromResult(main));

            await Try("Format > Strong from the menu", () => Menu(3, "StrongItem"), 'Z', () => Task.FromResult(main));

            await Try("View > Source code mode from the menu", () => Menu(-2, "SourceCodeModeItem"), 'V', () => Task.FromResult(main));
            await Try("View > Source code mode again (back to the visual editor)", () => Menu(-2, "SourceCodeModeItem"), 'Y', () => Task.FromResult(main));

            await Try("a heading clicked in the outline", async () =>
            {
                await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "outline" } });
                await Task.Delay(1500);
                System.Windows.Automation.AutomationElement? heading = null;
                for (var i = 0; i < 20 && heading == null; i++) { await Task.Delay(150); heading = FindIn(System.Windows.Automation.AutomationElement.FromHandle(window), e => e.Current.Name == "Two" && e.Current.ControlType != System.Windows.Automation.ControlType.Document); }
                ClickElement(heading ?? throw new CaseFailed("no Two in the outline"));
                await Task.Delay(1200);
            }, 'U', () => Task.FromResult(main));

            await Try("the find bar opened with Ctrl+F and closed with Esc", async () =>
            {
                await Chord(0x46, 0x21);
                // Esc once the bar has the keys, as a person presses it: sent at once, it could reach the text before
                // the bar took the focus, and the bar stayed open with the next letter typed into its search box.
                for (var i = 0; i < 40; i++)
                {
                    if (FocusedAutomationId() == "TextBoxSearch") break;
                    await Task.Delay(50);
                }
                Send(Scan(0x1B, 0x01, false), Scan(0x1B, 0x01, true));
                await Task.Delay(1200);
            }, 'L', () => Task.FromResult(main));

            await Try("the find bar closed with its close button", async () =>
            {
                await Chord(0x46, 0x21);
                System.Windows.Automation.AutomationElement? input = null;
                for (var i = 0; i < 20 && input == null; i++) { await Task.Delay(150); input = FindIn(System.Windows.Automation.AutomationElement.FromHandle(window), e => e.Current.ControlType == System.Windows.Automation.ControlType.Edit); }
                // The close button: the rightmost button level with the search box and right of it (the window's own
                // close button is higher up, in the title row).
                var box = (input ?? throw new CaseFailed("no search box")).Current.BoundingRectangle;
                var close = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button))
                    .Cast<System.Windows.Automation.AutomationElement>()
                    .Where(b => { var r = b.Current.BoundingRectangle; return r.Left >= box.Right && Math.Abs((r.Top + r.Height / 2) - (box.Top + box.Height / 2)) < box.Height; })
                    .OrderBy(b => b.Current.BoundingRectangle.Left).LastOrDefault() ?? throw new CaseFailed("no close button in the find bar");
                ClickElement(close);
                await Task.Delay(1200);
            }, 'H', () => Task.FromResult(main));

            await Try("the save question (Ctrl+W on a changed document) answered Cancel", async () =>
            {
                await Chord(0x57, 0x11);
                System.Windows.Automation.AutomationElement? cancel = null;
                for (var i = 0; i < 20 && cancel == null; i++) { await Task.Delay(150); cancel = FindAnywhere(e => e.Current.ControlType == System.Windows.Automation.ControlType.Button && (e.Current.Name == "取消" || e.Current.Name == "Cancel")); }
                ClickElement(cancel ?? throw new CaseFailed("no Cancel in the save question"));
                await Task.Delay(1200);
            }, 'G', () => Task.FromResult(main));

            await Try("Ctrl+Tab to the other tab", async () =>
            {
                second = await Open(c, Fixture("k06b.md", "# K06b\n"));
                await Task.Delay(1000);
                await c.Call("document.focus", new { documentId = second });
                await TypeInto(c, second, "B");
                await Task.Delay(500);
                Send(Key(0x11, false));
                await Task.Delay(80);
                Send(Scan(0x09, 0x0F, false), Scan(0x09, 0x0F, true));
                await Task.Delay(80);
                Send(Key(0x11, true));
                await Task.Delay(1500);
            }, 'M', Active);

            notes.Add("text: " + JsonConvert.SerializeObject(await TextOf(main)));
            Check(failed.Count == 0, "the letter typed next went nowhere after: " + string.Join("; ", failed));
        }
        finally
        {
            // Saved, so nothing asks to be saved later; then closed, so no tab of this case is left for the next one to
            // find (a window's last document closed is replaced by an empty one: the window stays).
            foreach (var doc in new[] { main, second }.Where(d => d.Length > 0))
                try { await c.Call("document.save", new { documentId = doc }); } catch { }
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = false } }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false }); } catch { }
            foreach (var doc in new[] { main, second }.Where(d => d.Length > 0))
                try { await c.Call("document.close", new { documentId = doc }); } catch { }
        }
    }

    // The same with an untitled document: no file, so no per-file caret memory to come back from.
    private static Task K03(List<string> notes) => SettingsRoundTrip(notes, untitled: true);

    private static async Task SettingsRoundTrip(List<string> notes, bool untitled)
    {
        using var c = await Session(untitled ? "e2e K03" : "e2e K02");
        const string text0 = "# K02\n\nfirst line\n\nsecond line\n\nthird line\n";
        string id;
        if (untitled)
        {
            id = (string)(await c.Call("document.create", new { text = text0, reveal = "document" }))["documentId"]!;
            await c.Call("document.get", new { documentId = id, consistency = "latest" });
        }
        else id = await Open(c, Fixture("k02.md", text0));
        var windowId = await WindowIdOf(c, id);
        await TypeInto(c, id, "A");
        await WaitForPage(c, id, t => t.Contains("third lineA"), "the first keystroke");
        // Up to the second paragraph (one Up: the blank lines between paragraphs are no lines here), its end, a letter.
        Send(Key(0x26, false), Key(0x26, true));
        await Task.Delay(150);
        Send(Key(0x23, false), Key(0x23, true));
        await Task.Delay(150);
        TypeChar('B');
        await WaitForPage(c, id, t => t.Contains("second lineB"), "B at the end of the second paragraph");
        var before = await PageState(c, windowId);
        // Ctrl+, twice, as the reader presses it: open the settings, close them.
        async Task<int> Menus() => ((JArray)(await c.Call("test.window.menuTitles", new { windowId }))["titles"]!).Count;
        await CtrlComma();
        await Task.Delay(2000);
        var inSettings = await Menus();
        if (inSettings != 0) notes.Add("screen after the first Ctrl+,: " + Screenshot("k02-settings"));
        await CtrlComma();
        await Task.Delay(1500);
        var back = await Menus();
        notes.Add($"menus: {inSettings} with the settings open, {back} after");
        Check(inSettings == 0 && back > 0, $"Ctrl+, opened the settings and Ctrl+, closed them (menus {inSettings}, then {back})");
        await c.Call("document.get", new { documentId = id, consistency = "latest" });
        await Task.Delay(500);
        var after = await PageState(c, windowId);
        notes.Add($"before {before}; after {after}");
        TypeChar('C');
        string? text = null;
        for (var i = 0; i < 30 && text?.Contains('C') != true; i++) { await Task.Delay(100); text = (string?)(await c.Call("test.editor.pageText", new { documentId = id }))["text"]; }
        Check(text?.Contains("second lineBC") == true, $"a letter typed after the settings closed goes where the caret was ({JsonConvert.SerializeObject(text)})");
    }

    // Ctrl+, as a person types it: the settings shortcut is a low-level keyboard hook reading the key state, and Ctrl
    // sent in the same batch as the comma was not down yet when the hook looked.
    private static async Task CtrlComma()
    {
        Send(Key(0x11, false));
        await Task.Delay(80);
        Send(Comma(false), Comma(true));
        await Task.Delay(80);
        Send(Key(0x11, true));
    }

    // The comma key with its scan code: the editor page (Chromium) reads the key from it, and a bare VK_OEM_COMMA
    // was not Ctrl+, there - the settings never opened.
    private static INPUT Comma(bool up) => new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0xBC, wScan = 0x33, dwFlags = up ? 0x0002u : 0u } } };

    // F11 puts the window in full screen: the main page then starts at the top edge of the screen. A 4 px row kept for
    // compact mode's top border stayed above it, a strip of window background along the top.
    private static async Task FS01(List<string> notes)
    {
        using var c = await Session("e2e FS01");
        var id = await Open(c, Fixture("fs01.md", "# FS01\n\nText\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await Activate(window);
        async Task<JToken> Layout() => await c.Call("test.window.layout", new { windowId });
        var before = await Layout();
        Send(Key(0x7A, false), Key(0x7A, true));
        JToken full = before;
        for (var i = 0; i < 30 && !(bool)full["fullScreen"]!; i++) { await Task.Delay(100); full = await Layout(); }
        await Task.Delay(800);
        full = await Layout();
        notes.Add($"before {before.ToString(Formatting.None)}; full screen {full.ToString(Formatting.None)}");
        try
        {
            Check((bool)full["fullScreen"]!, "F11 put the window in full screen");
            Check((double)full["mainPageTop"]! == 0, $"in full screen the main page starts at the top edge ({full["mainPageTop"]} px below it)");
        }
        finally
        {
            await Activate(window);
            Send(Key(0x7A, false), Key(0x7A, true));
            JToken after = full;
            for (var i = 0; i < 30 && (bool)after["fullScreen"]!; i++) { await Task.Delay(100); after = await Layout(); }
            await Task.Delay(500);
            after = await Layout();
            notes.Add("after " + after.ToString(Formatting.None));
            Check(!(bool)after["fullScreen"]! && (double)after["mainPageTop"]! == (double)before["mainPageTop"]!, "F11 again leaves full screen, the layout as it was");
        }
    }

    // After F11 twice the window could not be dragged by its title bar until a menu was opened or the settings were
    // visited. The drag is tried before full screen too, so a point that is no drag area does not pass for the bug.
    private static async Task FS02(List<string> notes)
    {
        using var c = await Session("e2e FS02");
        var id = await Open(c, Fixture("fs02.md", "# FS02\n\nText\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        async Task<JToken> Layout() => await c.Call("test.window.layout", new { windowId });
        // Pressed in the title area, moved 80 px right and 50 down, released: how far the window went.
        async Task<(int dx, int dy)> Drag(bool compact)
        {
            await Activate(window);
            GetWindowRect(window, out var r);
            // The title row: its middle. Compact (menus in the title row): right of the menus, left of the window buttons.
            int x = compact ? r.Right - 260 : (r.Left + r.Right) / 2, y = r.Top + (compact ? 16 : 12);
            SetCursorPos(x, y);
            await Task.Delay(150);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
            for (var i = 1; i <= 10; i++) { await Task.Delay(30); SetCursorPos(x + 8 * i, y + 5 * i); }
            await Task.Delay(150);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Task.Delay(400);
            GetWindowRect(window, out var after);
            return (after.Left - r.Left, after.Top - r.Top);
        }
        var compactBefore = (bool)(await c.Call("test.settings.get", new { windowId, name = "AppCompactMode" }))["value"]!;
        try
        {
            foreach (var compact in new[] { false, true })
            {
                await c.Call("test.settings.set", new { windowId, name = "AppCompactMode", value = compact });
                // Changed where a person changes it, on the settings page: coming back builds the main page anew, and
                // the compact menu row's drag areas are laid out when it is built.
                await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
                await Task.Delay(1200);
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(1500);
                var first = await Drag(compact);
                Check(Math.Abs(first.dx - 80) <= 4 && Math.Abs(first.dy - 50) <= 4, $"{(compact ? "compact" : "title row")}: before full screen the drag moves the window ({first})");
                await Activate(window);
                Send(Key(0x7A, false), Key(0x7A, true));
                JToken state = await Layout();
                for (var i = 0; i < 30 && !(bool)state["fullScreen"]!; i++) { await Task.Delay(100); state = await Layout(); }
                await Task.Delay(800);
                Send(Key(0x7A, false), Key(0x7A, true));
                for (var i = 0; i < 30 && (bool)state["fullScreen"]!; i++) { await Task.Delay(100); state = await Layout(); }
                await Task.Delay(800);
                var second = await Drag(compact);
                notes.Add($"{(compact ? "compact" : "title row")}: drag before {first}, after F11 twice {second}");
                if (second.dx == 0 && second.dy == 0)
                {
                    notes.Add("screen: " + Screenshot("fs02-" + (compact ? "compact" : "title")));
                    // What lies under the point pressed, and where the window's child windows are.
                    GetWindowRect(window, out var w);
                    int px = compact ? w.Right - 260 : (w.Left + w.Right) / 2, py = w.Top + (compact ? 16 : 12);
                    var under = WindowFromPoint(new POINT { X = px, Y = py });
                    var cls = new System.Text.StringBuilder(256);
                    GetClassName(under, cls, 256);
                    var children = new List<string>();
                    EnumChildWindows(window, (h, _) =>
                    {
                        var n = new System.Text.StringBuilder(256);
                        GetClassName(h, n, 256);
                        GetWindowRect(h, out var r);
                        children.Add($"{n} {h}:{r.Left},{r.Top},{r.Right},{r.Bottom}{(IsWindowVisible(h) ? "" : " hidden")}");
                        return true;
                    }, IntPtr.Zero);
                    notes.Add($"pressed at {px},{py} (window {w.Left},{w.Top},{w.Right},{w.Bottom}): under it {cls} {under}; children: {string.Join(" | ", children)}");
                }
                Check(Math.Abs(second.dx - 80) <= 4 && Math.Abs(second.dy - 50) <= 4, $"{(compact ? "compact" : "title row")}: out of full screen the same drag moves the window ({second})");
            }
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "AppCompactMode", value = compactBefore });
        }
    }

    // PlantUML blocks are drawn by plantuml.com from their source. Off by default (Settings > Editor): no image
    // pointing there, and the notice in its place; turned on, the image; off again, the notice.
    private static async Task PU01(List<string> notes)
    {
        using var c = await Session("e2e PU01");
        var id = await Open(c, Fixture("pu01.md", "# PU01\n\n```plantuml\nAlice -> Bob: hello\n```\n\nText\n"));
        var windowId = await WindowIdOf(c, id);
        // An image's address as asked for: an http server's is fetched by the app since PR #3 (its own endpoint, the server's
        // address in its "src" parameter - the page loads none over http itself).
        const string script = "(() => { const off = document.querySelector('.ag-plantuml-off'); " +
            "const real = i => { const s = i.getAttribute('src') || ''; try { return new URL(s, location.href).searchParams.get('src') || s } catch { return s } }; " +
            "const img = [...document.querySelectorAll('img')].find(i => real(i).includes('/svg/~h')); " +
            "return { remote: [...document.querySelectorAll('img')].filter(i => real(i).includes('plantuml.com')).length, src: img ? real(img) : null, " +
            "off: !!off, notice: off ? getComputedStyle(off, '::before').content : null, " +
            // The page's strings under both names: the Windows host answers camel-cased, the stylesheet reads both.
            "strings: ['FirstEditWarning', 'firstEditWarning', 'InputMathFormula', 'inputMathFormula'].map(k => document.documentElement.style.getPropertyValue('--' + k).length) } })()";
        async Task<JToken> Page() { await Task.Delay(1200); return (await c.Call("test.editor.eval", new { windowId, script }))["result"]!; }
        var before = await Page();
        notes.Add("default: " + before.ToString(Formatting.None));
        Check((int)before["remote"]! == 0, "by default no image points at plantuml.com");
        Check((bool)before["off"]! && ((string?)before["notice"] ?? "").Contains("PlantUML"), "by default the block shows the notice");
        Check(before["strings"]!.All(n => (int)n! > 0), "the page's strings are there under both names (the first-edit notice read one the host never sent)");
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "RenderPlantUml", value = true });
            var on = await Page();
            notes.Add("on: " + on.ToString(Formatting.None));
            Check((int)on["remote"]! == 1 && !(bool)on["off"]!, "turned on, the diagram is drawn by plantuml.com");
            // "Alice -> Bob: hello" in PlantUML's hex encoding: the address used to end in "undefined".
            Check((string?)on["src"] == "https://www.plantuml.com/plantuml/svg/~h416c696365202d3e20426f623a2068656c6c6f", $"the address carries the diagram's text ({on["src"]})");
            // A server of the person's own (Settings > Editor > PlantUML server) draws it instead, at once.
            await c.Call("test.settings.set", new { windowId, name = "PlantUmlServer", value = "http://127.0.0.1:9/plantuml/" });
            var own = await Page();
            notes.Add("own server: " + own.ToString(Formatting.None));
            Check((string?)own["src"] == "http://127.0.0.1:9/plantuml/svg/~h416c696365202d3e20426f623a2068656c6c6f" && (int)own["remote"]! == 0, $"the address is the server set, nothing goes to plantuml.com ({own["src"]})");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "PlantUmlServer", value = "" });
            await c.Call("test.settings.set", new { windowId, name = "RenderPlantUml", value = false });
        }
        var after = await Page();
        notes.Add("off again: " + after.ToString(Formatting.None));
        Check((int)after["remote"]! == 0 && (bool)after["off"]!, "off again, the notice and no image");
    }

    // A PNG of one pixel; the byte after the signature makes each one different.
    private static byte[] Png(byte variant) => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, variant, 1, 2, 3 };

    private const string IU01Text = "# IU01\n\n![a](iu01-images/a.png)\n\n![a again](iu01-images/a.png \"title\")\n\n" +
        "![space](<iu01-images/b b.png>)\n\n![encoded](iu01-images/b%20b.png)\n\n![web](https://example.com/x.png)\n\n" +
        "![missing](iu01-images/missing.png)\n\n![copy](iu01-images/a-copy.png)\n\n<img src=\"iu01-images/a.png\" width=\"10\">\n\n`![code](iu01-images/a.png)`\n\n" +
        "```md\n![fence](iu01-images/a.png)\n```\n";

    private static async Task IU01(List<string> notes)
    {
        using var c = await Session("e2e IU01");
        var images = Path.Combine(Path.GetDirectoryName(Fixture("iu01.md", IU01Text))!, "iu01-images");
        Directory.CreateDirectory(images);
        File.WriteAllBytes(Path.Combine(images, "a.png"), Png(1));
        File.WriteAllBytes(Path.Combine(images, "b b.png"), Png(2));
        // a.png's picture under another name: the upload history gives it a.png's address.
        File.WriteAllBytes(Path.Combine(images, "a-copy.png"), Png(1));
        var log = Path.Combine(images, "uploads.log");
        File.Delete(log);
        var id = await Open(c, Path.Combine(Path.GetDirectoryName(images)!, "iu01.md"));
        var windowId = await WindowIdOf(c, id);
        var script = "function Upload-Image([string]$path) {\n" +
            $"  Add-Content -LiteralPath '{log}' -Value $path\n" +
            "  'https://img.test/' + [IO.Path]::GetFileName($path).Replace(' ', '-')\n}\n";
        var configured = await c.Call("test.images.configure", new { windowId, method = "powershell", config = new { script } });
        notes.Add("configured: " + configured["id"]);
        Check((int?)configured["default"] == (int)configured["id"]!, "the new configuration is the one uploads use");

        var before = await Revision(c, id);
        var result = await c.Call("test.images.uploadAll", new { windowId });
        notes.Add("result: " + result.ToString(Formatting.None));
        var uploads = File.Exists(log) ? File.ReadAllLines(log) : new string[0];
        notes.Add("script calls: " + string.Join(" | ", uploads));
        Check((int)result["Files"]! == 4 && (int)result["Uploaded"]! == 3 && (int)result["Reused"]! == 1, "four files are named (one missing), three get addresses, one of them a.png's");
        Check(uploads.Length == 2, $"each picture is uploaded once, however often and under whatever name it is used ({uploads.Length} calls)");
        Check(result["Failures"]!.Count() == 1 && (string?)result["Failures"]![0]!["Address"] == "iu01-images/missing.png", "the missing file is the one failure");
        var text = (string)(await Get(c, id))["text"]!;
        notes.Add("text: " + JsonConvert.SerializeObject(text));
        var expected = IU01Text
            .Replace("](iu01-images/a.png", "](https://img.test/a.png")
            .Replace("<iu01-images/b b.png>", "<https://img.test/b-b.png>")
            .Replace("(iu01-images/b%20b.png)", "(https://img.test/b-b.png)")
            .Replace("(iu01-images/a-copy.png)", "(https://img.test/a.png)")
            .Replace("src=\"iu01-images/a.png\"", "src=\"https://img.test/a.png\"")
            .Replace("`![code](https://img.test/a.png)`", "`![code](iu01-images/a.png)`")
            .Replace("![fence](https://img.test/a.png)", "![fence](iu01-images/a.png)");
        Check(text == expected, "every use of an uploaded file has its new address; the web image, the missing file and the code are as they were");
        Check(await Revision(c, id) == before + 1, "the addresses changed in one edit");

        await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id), reveal = "document" });
        Check((string)(await Get(c, id))["text"]! == IU01Text, "one undo puts every local path back");

        var again = await c.Call("test.images.uploadAll", new { windowId });
        notes.Add("again: " + again.ToString(Formatting.None));
        Check((int)again["Uploaded"]! == 3 && (int)again["Reused"]! == 3, "run again on the restored text, every address comes from the history");
        Check(File.ReadAllLines(log).Length == 2, "and the upload script is not called again");
        await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id), reveal = "document" });
    }

    // Audit 2026-12-23 M4: a received document naming ![](C:/Users/me/.ssh/id_rsa) had that file uploaded to the image
    // host (often a public bucket), its address written back. Only pictures (by name and content) go up now; the rest are
    // named in the result, and the pictures from outside the document's folder are what the first dialog lists.
    private const string IU11Text = "# IU11\n\n![ok](pics/ok.png)\n\n![key](pics/id_rsa)\n\n![disguised](pics/key.png)\n\n" +
        "![svg](pics/text.svg)\n\n![far](../iu11-far.png)\n";

    private static async Task IU11(List<string> notes)
    {
        using var c = await Session("e2e IU11");
        var root = Path.Combine(fixtures, "iu11");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        var folder = Path.Combine(root, "doc");
        Directory.CreateDirectory(Path.Combine(folder, "pics"));
        var doc = Path.Combine(folder, "iu11.md");
        File.WriteAllText(doc, IU11Text, new UTF8Encoding(false));
        File.WriteAllBytes(Path.Combine(folder, "pics", "ok.png"), Png(11));
        var key = "-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXktdjEAAAAABG5vbmUAAAAEbm9uZQ\n-----END OPENSSH PRIVATE KEY-----\n";
        File.WriteAllText(Path.Combine(folder, "pics", "id_rsa"), key);
        File.WriteAllText(Path.Combine(folder, "pics", "key.png"), key);
        File.WriteAllText(Path.Combine(folder, "pics", "text.svg"), "<html><body>not a drawing</body></html>");
        var far = Path.Combine(root, "iu11-far.png");
        File.WriteAllBytes(far, Png(12));
        var log = Path.Combine(root, "uploads.log");
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        var script = "function Upload-Image([string]$path) {\n" +
            $"  Add-Content -LiteralPath '{log}' -Value $path\n" +
            "  'https://img.test/' + [IO.Path]::GetFileName($path)\n}\n";
        await c.Call("test.images.configure", new { windowId, method = "powershell", config = new { script } });

        var result = await c.Call("test.images.uploadAll", new { windowId });
        notes.Add("result: " + result.ToString(Formatting.None));
        var uploads = File.Exists(log) ? File.ReadAllLines(log) : new string[0];
        notes.Add("script calls: " + string.Join(" | ", uploads));
        Check(uploads.Length == 2 && uploads.Any(u => u.EndsWith("ok.png")) && uploads.Any(u => u.EndsWith("iu11-far.png")),
            $"only the two pictures went to the upload script ({uploads.Length} calls)");
        Check(!uploads.Any(u => u.EndsWith("id_rsa") || u.EndsWith("key.png") || u.EndsWith("text.svg")), "the key file, renamed or not, and the page called .svg were not uploaded");
        Check((int)result["Files"]! == 5 && (int)result["Uploaded"]! == 2 && (int?)result["NotPictures"] == 3, "five files named, two uploaded, three not pictures");
        var failed = result["Failures"]!.Select(f => (string)f["Address"]!).OrderBy(a => a, StringComparer.Ordinal).ToList();
        Check(failed.SequenceEqual(new[] { "pics/id_rsa", "pics/key.png", "pics/text.svg" }), "the result names each file left out: " + string.Join(", ", failed));
        var outside = result["Outside"]?.Select(o => (string)o!).ToList() ?? new List<string>();
        Check(outside.Count == 1 && string.Equals(Path.GetFullPath(outside[0]), Path.GetFullPath(far), StringComparison.OrdinalIgnoreCase),
            "the picture from outside the document's folder is the one listed before the upload: " + string.Join(", ", outside));
        var text = (string)(await Get(c, id))["text"]!;
        notes.Add("text: " + JsonConvert.SerializeObject(text));
        Check(text == IU11Text.Replace("](pics/ok.png)", "](https://img.test/ok.png)").Replace("](../iu11-far.png)", "](https://img.test/iu11-far.png)"),
            "the pictures have their web addresses; the files that are not pictures keep their paths");
        await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id), reveal = "document" });
    }

    // A screenshot uploaded went up as "tmpXXXX.tmp" (an S3 object a browser downloads rather than shows); copying a
    // second, different picture of an existing name saved it as "name (2)" but wrote the first one's name into the
    // document; and a new upload configuration started switched off, in no menu.
    private static async Task IU04(List<string> notes)
    {
        using var c = await Session("e2e IU04");
        var doc = Fixture("iu04.md", "# IU04\n");
        var folder = Path.Combine(Path.GetDirectoryName(doc)!, "iu04");
        if (Directory.Exists(folder)) Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        try
        {
            // The screenshot: a real PNG, which the clipboard image decodes and encodes again.
            var shot = Path.Combine(folder, "shot-source.png");
            using (var bitmap = new System.Drawing.Bitmap(3, 2))
            {
                bitmap.SetPixel(1, 1, System.Drawing.Color.Red);
                bitmap.Save(shot, System.Drawing.Imaging.ImageFormat.Png);
            }
            var received = Path.Combine(folder, "received");
            var log = Path.Combine(folder, "uploads.log");
            var script = "function Upload-Image([string]$path) {\n" +
                $"  Add-Content -LiteralPath '{log}' -Value $path\n" +
                $"  Copy-Item -LiteralPath $path -Destination '{received}'\n" +
                "  'https://img.test/' + [IO.Path]::GetFileName($path)\n}\n";
            var configured = await c.Call("test.images.configure", new { windowId, method = "powershell", config = new { script } });
            notes.Add("configured: " + configured.ToString(Formatting.None));

            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "Upload" });
            var pasted = await c.Call("test.images.paste", new { windowId, path = shot });
            var called = File.Exists(log) ? File.ReadAllLines(log) : new string[0];
            notes.Add($"pasted: {pasted.ToString(Formatting.None)}; the script got: {string.Join(" | ", called)}");
            Check(called.Length == 1 && Path.GetFileName(called[0]) == "image.png", "the pasted screenshot reaches the uploader as image.png");
            var bytes = File.Exists(received) ? File.ReadAllBytes(received) : new byte[0];
            Check(bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47, "and the file is a PNG");
            Check((string?)pasted["address"] == "https://img.test/image.png", "the address the script returned is the one inserted");

            // Two different pictures both called pic.png, copied into one folder.
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageAction", value = "CopyToPath" });
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageCopyPath", value = "./iu04/copies" });
            var first = Path.Combine(folder, "one", "pic.png");
            var second = Path.Combine(folder, "two", "pic.png");
            Directory.CreateDirectory(Path.GetDirectoryName(first)!);
            Directory.CreateDirectory(Path.GetDirectoryName(second)!);
            File.WriteAllBytes(first, Png(1));
            File.WriteAllBytes(second, Png(2));
            // In one insertion, each in a paragraph of its own (one at a time, each replaced the one before, still selected).
            await c.Call("test.images.insert", new { windowId, paths = new[] { first, second, first } });
            await Task.Delay(1000);
            var text = (string)(await Get(c, id))["text"]!;
            notes.Add("text: " + JsonConvert.SerializeObject(text));
            var copies = Path.Combine(folder, "copies");
            notes.Add("copies: " + string.Join(", ", Directory.Exists(copies) ? Directory.GetFiles(copies).Select(Path.GetFileName) : new string[0]));
            Check(File.Exists(Path.Combine(copies, "pic (2).png")) && File.ReadAllBytes(Path.Combine(copies, "pic (2).png")).SequenceEqual(Png(2)), "the second picture is saved as pic (2).png");
            Check(text.Contains("pic%20(2).png") || text.Contains("pic (2).png"), "and the document points at pic (2).png");
            Check(System.Text.RegularExpressions.Regex.Matches(text, @"copies/pic\.png").Count == 2, "the first picture, inserted twice, is pic.png both times");
            Check(Directory.GetFiles(copies).Length == 2, "and is not copied a second time");
            Check((bool?)configured["enabledOnCreate"] == true, "a new upload configuration starts enabled");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "InsertClipboardImageAction", value = "None" });
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageAction", value = "None" });
            await c.Call("test.settings.set", new { windowId, name = "InsertLocalImageCopyPath", value = "./images" });
        }
    }

    private static async Task IN01(List<string> notes)
    {
        using var c = await Session("e2e IN01");
        const string original = "# IN01\n\nEnd\n";
        var doc = Fixture("in01.md", original);
        var folder = Path.Combine(Path.GetDirectoryName(doc)!, "in01-images");
        Directory.CreateDirectory(folder);
        // Not in alphabetical order, and one name with a space: the order is the drop's.
        var names = new[] { "z first.png", "a-second.png", "m-third.png" };
        var paths = names.Select((n, i) => { var p = Path.Combine(folder, n); File.WriteAllBytes(p, Png((byte)(20 + i))); return p; }).ToArray();
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(500);
        var before = await Revision(c, id);
        await c.Call("test.images.insert", new { windowId, paths });
        string text = "";
        for (var i = 0; i < 30 && !(text = (string)(await Get(c, id))["text"]!).Contains("m-third"); i++) await Task.Delay(200);
        notes.Add("text: " + JsonConvert.SerializeObject(text));
        var paragraphs = text.TrimEnd('\n').Split("\n\n");
        var images = paragraphs.Select((p, i) => (p, i)).Where(x => x.p.StartsWith("![")).ToList();
        Check(images.Count == 3 && images.All(x => System.Text.RegularExpressions.Regex.IsMatch(x.p, @"^!\[[^\]]*\]\([^)\s]+\)$")), "three images, each a paragraph of its own and nothing else");
        Check(images[0].p.StartsWith("![z first]") && images[1].p.StartsWith("![a-second]") && images[2].p.StartsWith("![m-third]"), "in the drop's order, named after their files");
        Check(images[1].i == images[0].i + 1 && images[2].i == images[1].i + 1, "next to each other");
        Check(string.Join("\n\n", paragraphs.Where(p => !p.StartsWith("![")).ToArray()) + "\n" == original, "the rest of the document is as it was");
        notes.Add($"revision {before} -> {await Revision(c, id)}");
        await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id), reveal = "document" });
        await Task.Delay(300);
        Check((string)(await Get(c, id))["text"]! == original, "one undo takes all three out");
    }

    /// <summary>Characters sent as Unicode input: what an editor reads as text arrives whatever the keyboard layout or IME.</summary>
    private sealed record Typed(string Text);

    // Real key presses into the focused page, as a keyboard sends them: each character by its virtual key (with Shift
    // when the layout needs it), the rest by virtual key, Ctrl+key as a chord. Characters sent as Unicode input
    // (TypeChar) reach the page's keydown with the wrong key, which reading mode's keys read.
    private static void Keys(params object[] keys)
    {
        foreach (var k in keys)
        {
            if (k is Typed typed) foreach (var ch in typed.Text) TypeChar(ch);
            else if (k is string text)
                foreach (var ch in text)
                {
                    var scan = VkKeyScanW(ch);
                    var vk = (ushort)(scan & 0xff);
                    if ((scan & 0x100) != 0) Send(Key(0x10, false), Key(vk, false), Key(vk, true), Key(0x10, true));
                    else Send(Key(vk, false), Key(vk, true));
                    Thread.Sleep(30);
                }
            else if (k is ushort vk) Send(Key(vk, false), Key(vk, true));
            // A key code written as a plain number (Keys(0x26)) is an int: once let through unsent (TG04, hp job 288).
            else if (k is int code) Send(Key((ushort)code, false), Key((ushort)code, true));
            else if (k is ValueTuple<string, ushort> chord && chord.Item1 == "ctrl") Send(Key(0x11, false), Key(chord.Item2, false), Key(chord.Item2, true), Key(0x11, true));
            Thread.Sleep(60);
        }
    }

    private static async Task VI01(List<string> notes)
    {
        using var c = await Session("e2e VI01");
        const string original = "# VI01\n\none\ntwo\nthree\n";
        var path = Fixture("vi01.md", original);
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = true });
            await c.Call("test.settings.set", new { windowId, name = "VimMode", value = true });
            await Task.Delay(800);
            var window = await WindowOf(windowId, c);
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await c.Call("test.editor.eval", new { windowId, script = "document.querySelector('.CodeMirror').CodeMirror.focus(), 0" });
            await Task.Delay(300);
            async Task<string> Text() { await Task.Delay(500); return (string)(await Get(c, id))["text"]!; }
            async Task<string?> Badge() => (string?)(await c.Call("test.editor.eval", new { windowId, script = "(document.querySelector('.vim-mode-badge') || {}).textContent || null" }))["result"];

            Check(await Badge() == "-- NORMAL --", $"the badge says normal mode ({await Badge()})");
            await c.Call("test.editor.eval", new { windowId, script = "(window.__keys = [], window.addEventListener('keydown', e => window.__keys.push(e.key + (e.ctrlKey ? '^' : '')), true), 0)" });
            Keys(new Typed("gg2jdd"), new Typed("A!"), (ushort)0x1B);
            notes.Add("page saw: " + (await c.Call("test.editor.eval", new { windowId, script = "JSON.stringify({ keys: window.__keys, active: document.activeElement && (document.activeElement.tagName + '.' + document.activeElement.className), state: window.__typedownVimWants ? 'loaded' : 'none' })" }))["result"]);
            var edited = await Text();
            notes.Add("after dd, A!, Esc: " + JsonConvert.SerializeObject(edited));
            Check(edited == "# VI01\n\ntwo!\nthree\n", "dd deleted the line, A appended, Esc left insert mode");

            // Ctrl+V is the application's paste; with Vim keys in normal mode it is Vim's block visual.
            Keys(new Typed("gg"), ("ctrl", (ushort)0x56), new Typed("jd"));
            var block = await Text();
            notes.Add("after Ctrl+V j d: " + JsonConvert.SerializeObject(block));
            Check(block == " VI01\n\ntwo!\nthree\n", "Ctrl+V j d deleted the first column of two lines (block visual)");
            Keys(new Typed("u"));
            Check(await Text() == "# VI01\n\ntwo!\nthree\n", "u undid it");

            Keys(new Typed(":w"), (ushort)0x0D);
            await Task.Delay(800);
            Check(Disk(path) == "# VI01\n\ntwo!\nthree\n", $"the file holds the text after :w ({JsonConvert.SerializeObject(Disk(path))})");
            Check((bool)(await Get(c, id))["saved"]!, ":w left the document saved");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "VimMode", value = false });
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
        }
    }

    private static async Task VI02(List<string> notes)
    {
        using var c = await Session("e2e VI02");
        var text = new StringBuilder("# VI02\n\n");
        for (var i = 1; i <= 6; i++)
        {
            text.Append($"## Part {i}\n\n");
            for (var j = 1; j <= 12; j++) text.Append($"Paragraph {i}.{j} of the long document.\n\n");
        }
        var id = await Open(c, Fixture("vi02.md", text.ToString()));
        var windowId = await WindowIdOf(c, id);
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "VimMode", value = true });
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            await Task.Delay(800);
            var window = await WindowOf(windowId, c);
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            async Task<JToken> Page() { await Task.Delay(300); return (await c.Call("test.editor.eval", new { windowId, script = "(() => { const h = [...document.querySelectorAll('#editor h2')].find(e => Math.abs(e.getBoundingClientRect().top) < 40); return { y: Math.round(scrollY), h: innerHeight, heading: h ? h.textContent : null } })()" }))["result"]!; }

            Keys("G");
            var end = await Page();
            notes.Add("G: " + end.ToString(Formatting.None));
            Check((int)end["y"]! > 1000, "G goes to the end");
            Keys("gg");
            Check((int)(await Page())["y"]! == 0, "gg goes back to the top");
            // The document's title is the first heading; Part 1 the second.
            Keys("2]]");
            var heading = await Page();
            notes.Add("2]]: " + heading.ToString(Formatting.None));
            Check(((string?)heading["heading"]) is string h1 && h1.EndsWith("Part 1"), "2]] brings the second heading below the top to the top");
            Keys("2]]");
            Check(((string?)(await Page())["heading"]) is string h3 && h3.EndsWith("Part 3"), "2]] again: two headings on");
            Keys("[[");
            Check(((string?)(await Page())["heading"]) is string h2 && h2.EndsWith("Part 2"), "[[ the previous heading");
            var before = (int)(await Page())["y"]!;
            Keys(("ctrl", (ushort)0x44));
            var half = await Page();
            notes.Add("Ctrl+D: " + half.ToString(Formatting.None));
            Check((int)half["y"]! - before > (int)half["h"]! / 3, "Ctrl+D scrolls half a page");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await c.Call("test.settings.set", new { windowId, name = "VimMode", value = false });
        }
    }

    private static async Task TH01(List<string> notes)
    {
        using var c = await Session("e2e TH01");
        var id = await Open(c, Fixture("th01.md", "# TH01\n\nText\n"));
        var windowId = await WindowIdOf(c, id);
        // The page's background variable, and what the source editor is painted with when it is shown.
        async Task<JToken> Colours()
        {
            await Task.Delay(1200);
            return (await c.Call("test.editor.eval", new { windowId, script = "(() => { const cm = document.querySelector('.CodeMirror'); return { bg: getComputedStyle(document.documentElement).getPropertyValue('--editorBgColor').trim(), cm: cm ? getComputedStyle(cm).backgroundColor : null, order: [...document.head.querySelectorAll('link[id^=link_style], style[id^=typedown-]')].map(e => e.id) } })()" }))["result"]!;
        }
        try
        {
            // As the View menu picks a theme: a custom one brings its base (light for both used here), and the window -
            // its menus included - draws light. Set alone, the setting left the window dark under a light theme.
            async Task Apply(string theme)
            {
                await c.Call("test.theme.apply", new { windowId, customTheme = theme });
                await Task.Delay(800);
                var applied = await c.Call("test.theme.apply", new { windowId, customTheme = theme });
                notes.Add($"{theme}: " + applied.ToString(Formatting.None));
                Check((string?)applied["appTheme"] == "Light" && (string?)applied["actualTheme"] == "Light", $"the window draws light under {theme} ({applied.ToString(Formatting.None)})");
            }
            await Apply("sepia");
            var visual = await Colours();
            notes.Add("visual, sepia: " + visual.ToString(Formatting.None));
            Check((string?)visual["bg"] == "#f4ecd8", $"visual mode has the theme's background ({visual["bg"]})");
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            var reading = await Colours();
            notes.Add("reading: " + reading.ToString(Formatting.None));
            Check((string?)reading["bg"] == "#f4ecd8", $"reading mode has it ({reading["bg"]})");
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = true });
            var source = await Colours();
            notes.Add("source: " + source.ToString(Formatting.None));
            Check((string?)source["cm"] == "rgb(244, 236, 216)", $"source mode paints the editor with it ({source["cm"]})");
            // Changed while in source mode: shown at once, not after the next mode switch.
            await Apply("solarized-light");
            var changed = await Colours();
            notes.Add("source, solarized-light: " + changed.ToString(Formatting.None));
            Check((string?)changed["cm"] != "rgb(244, 236, 216)" && (string?)changed["bg"] != "#f4ecd8", "a theme changed in source mode shows at once");
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
            var back = await Colours();
            notes.Add("visual again: " + back.ToString(Formatting.None));
            Check((string?)back["bg"] == (string?)changed["bg"], "back in visual mode the same theme");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await c.Call("test.theme.apply", new { windowId, builtIn = "Default" });
        }
    }

    // The marks of what is chosen in the side pane stayed the system blue under every custom theme: WinUI draws them in
    // the accent colour it takes from Windows, and only the page was given the theme's accent.
    /// <summary>
    /// The window's top pixel row against the content just under it, light and dark, with no dialog and with the save
    /// question open: the row is the window's own frame on Windows 10 (the content is extended into the title bar), drawn
    /// by the system in its own theme unless the app says which; a dialog's smoke then stopped one pixel short of the top.
    /// </summary>
    private static async Task DM01(List<string> notes)
    {
        using var c = await Session("e2e DM01");
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        const string text = "# DM01\n";
        var path = Fixture("dm01.md", text);
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        System.Drawing.Color Pixel(int x, int y)
        {
            using var b = new System.Drawing.Bitmap(1, 1);
            using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, new System.Drawing.Size(1, 1));
            return b.GetPixel(0, 0);
        }
        string Hex(System.Drawing.Color k) => $"#{k.R:X2}{k.G:X2}{k.B:X2}";
        // Over a few points along the edge (left of the caption buttons, right of the menu bar's titles).
        List<string> Mismatches(string when)
        {
            DwmGetWindowAttribute(window, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out RECT r, Marshal.SizeOf<RECT>());
            var wrong = new List<string>();
            var seen = new List<string>();
            foreach (var fx in new[] { 0.45, 0.6, 0.7 })
            {
                var x = r.Left + (int)((r.Right - r.Left) * fx);
                var top = Pixel(x, r.Top);
                var under = Pixel(x, r.Top + 3);
                seen.Add($"{Hex(top)}/{Hex(under)}");
                if (Math.Abs(top.R - under.R) + Math.Abs(top.G - under.G) + Math.Abs(top.B - under.B) > 24)
                    wrong.Add($"{when} at x={x}: top {Hex(top)}, under it {Hex(under)}");
            }
            notes.Add($"{when}: top/under " + string.Join(" ", seen));
            // Where the client area and the content's child windows begin, under the window's top.
            var origin = new POINT();
            DmClientToScreen(window, ref origin);
            var children = new List<string>();
            EnumChildWindows(window, (child, _) =>
            {
                var name = new System.Text.StringBuilder(128);
                GetClassName(child, name, name.Capacity);
                GetWindowRect(child, out var cr);
                children.Add($"{name} top+{cr.Top - r.Top} h{cr.Bottom - cr.Top}");
                return true;
            }, IntPtr.Zero);
            notes.Add($"{when}: frame top {r.Top}, client top+{origin.Y - r.Top}, children: {string.Join(", ", children)}");
            return wrong;
        }
        var failures = new List<string>();
        try
        {
            foreach (var theme in new[] { "light", "dark" })
            {
                await SetSetting(c, "appearance.theme", JObject.FromObject(new { kind = "builtIn", id = theme }));
                await Activate(window);
                await Task.Delay(1000);
                failures.AddRange(Mismatches(theme));
                await TypeInto(c, id, "x");
                Check(await Eventually(async () => ((string?)(await Get(c, id))["text"] ?? "").Contains('x'), 3000), $"{theme}: the typed x reached the document");
                await Activate(window);
                // As K06 types it: Ctrl held, W with its scan code (the editor page reads the scan code).
                INPUT W(bool up) => new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = 0x57, wScan = 0x11, dwFlags = up ? 0x0002u : 0u } } };
                Send(Key(0x11, false));
                await Task.Delay(80);
                Send(W(false), W(true));
                await Task.Delay(80);
                Send(Key(0x11, true));
                var root = System.Windows.Automation.AutomationElement.FromHandle(window);
                System.Windows.Automation.AutomationElement? cancel = null;
                for (var i = 0; i < 30 && cancel == null; i++)
                {
                    await Task.Delay(150);
                    cancel = Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "CloseButton"));
                }
                if (cancel == null) throw new CaseFailed($"{theme}: Ctrl+W on a changed document showed no save question");
                await Task.Delay(800); // the smoke fades in
                failures.AddRange(Mismatches(theme + " with a dialog"));
                ((System.Windows.Automation.InvokePattern)cancel.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
                await Task.Delay(500);
                Check(((string?)(await Get(c, id))["text"] ?? "").Contains('x'), $"{theme}: Cancel kept the document with its change");
                await c.Call("document.focus", new { documentId = id });
                await c.Call("document.replace", new { documentId = id, text, baseRevision = await Revision(c, id) });
                await c.Call("document.save", new { documentId = id });
            }
            if (failures.Count > 0)
                throw new CaseFailed(string.Join("; ", failures) + "; screen: " + Screenshot("DM01-" + DateTime.Now.ToString("HHmmss")));
        }
        finally
        {
            await SetSetting(c, "appearance.theme", JObject.FromObject(new { kind = "builtIn", id = "system" }));
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    private static async Task TH03(List<string> notes)
    {
        using var c = await Session("e2e TH03");
        var id = await Open(c, Fixture("th03.md", "# TH03\n\n## One\n\nText\n\n## Two\n\nMore\n"));
        var windowId = await WindowIdOf(c, id);
        const string Dracula = "#FFBD93F9";
        async Task<List<(string Where, string? Fill)>> Indicators(string page, string when)
        {
            await c.Call("window.setView", new { windowId, sidePane = new { open = true, page } });
            await Task.Delay(1500);
            // The pointer over a row, as a hand leaves it: a row under the pointer draws its mark from keys of its own
            // (the selected heading turned the system blue whenever the mouse was over it).
            if (page == "outline" && Deep.First(System.Windows.Automation.AutomationElement.FromHandle(await WindowOf(windowId, c)),
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "One")) is { } row)
            {
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                var r = row.Current.BoundingRectangle;
                SetCursorPos((int)(r.Left + r.Width / 2) - 3, (int)(r.Top + r.Height / 2));
                for (var i = 0; i < 3; i++) { await Task.Delay(60); Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = 1, dy = 0, dwFlags = 0x0001 } } }); }
                await Task.Delay(500);
            }
            else if (page == "outline") notes.Add($"{when}: no outline row named One to hover");
            var raw = (JArray)(await c.Call("test.pane.accent", new { windowId }))["indicators"]!;
            var found = raw.Select(x => ((string)x["where"]!, (string?)x["fill"])).ToList();
            // Every mark in detail where the colours disagree: what it belongs to and where its brush comes from.
            if (found.Select(x => x.Item2).Distinct().Count() > 1)
                foreach (var x in raw) notes.Add($"{when}, {page}: mark {x.ToString(Newtonsoft.Json.Formatting.None)}");
            notes.Add($"{when}, {page}: " + string.Join(", ", found.GroupBy(x => x).Select(g => $"{g.Key.Item1} {g.Key.Item2} x{g.Count()}")));
            return found;
        }
        var view = await c.Call("window.getView", new { windowId });
        try
        {
            await c.Call("test.theme.apply", new { windowId, customTheme = "dracula" });
            foreach (var (page, where) in new[] { ("outline", "outline"), ("files", "folder") })
            {
                var marks = await Indicators(page, "dracula");
                Check(marks.Any(x => x.Where == where), $"the {where} rows have selection pills ({marks.Count} indicators in all)");
                Check(marks.Where(x => x.Where == where).All(x => x.Fill == Dracula), $"dracula: the {where} rows' pills are its accent");
                Check(marks.Where(x => x.Where == "tabs").All(x => x.Fill == Dracula), "dracula: the bar under Files/Outline is its accent");
            }
            await c.Call("test.theme.apply", new { windowId, builtIn = "Default" });
            var plain = await Indicators("outline", "default");
            Check(plain.Any(x => x.Where == "outline") && plain.All(x => x.Fill != Dracula), "no custom theme: the system accent again");
        }
        finally
        {
            try { await c.Call("test.theme.apply", new { windowId, builtIn = "Default" }); } catch { }
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = (bool)view["sidePane"]!["open"]!, page = (string)view["sidePane"]!["page"]! } }); } catch { }
        }
    }

    private static async Task TH07(List<string> notes)
    {
        using var c = await Session("e2e TH07");
        var id = await Open(c, Fixture("th07.md", "# TH07\n\nText\n"));
        var windowId = await WindowIdOf(c, id);
        async Task<(string? Button, string? Text, List<string> Toggle, List<string> Check)> Controls(string when)
        {
            await Task.Delay(800);
            var r = await c.Call("test.theme.controls", new { windowId });
            notes.Add($"{when}: {r.ToString(Newtonsoft.Json.Formatting.None)}");
            var parts = ((JObject)r["parts"]!).Properties().ToList();
            return ((string?)r["button"], (string?)r["buttonText"],
                parts.Where(p => p.Name.StartsWith("toggle.")).Select(p => (string)p.Value!).ToList(),
                parts.Where(p => p.Name.StartsWith("check.")).Select(p => (string)p.Value!).ToList());
        }
        try
        {
            // Text on the accent is black or white, whichever reads on it: black on Dracula's light purple, white on
            // Solarized's blue.
            const string Dracula = "#FFBD93F9", Solarized = "#FF268BD2";
            await c.Call("test.theme.apply", new { windowId, customTheme = "dracula" });
            var dracula = await Controls("dracula");
            Check(dracula.Button == Dracula, $"dracula: the accent button is its accent ({dracula.Button})");
            Check(dracula.Toggle.Contains(Dracula), "dracula: the switch turned on is its accent");
            Check(dracula.Check.Contains(Dracula), "dracula: the ticked check box is its accent");
            Check(dracula.Text == "#FF000000", $"dracula: black text on its light purple ({dracula.Text})");
            await c.Call("test.theme.apply", new { windowId, customTheme = "solarized-light" });
            var solarized = await Controls("solarized-light");
            Check(solarized.Button == Solarized, $"solarized-light: the accent button is its blue ({solarized.Button})");
            Check(solarized.Text == "#FFFFFFFF", $"solarized-light: white text on its blue ({solarized.Text})");
            await c.Call("test.theme.apply", new { windowId, builtIn = "Default" });
            var plain = await Controls("default");
            Check(plain.Button is not null && plain.Button != Dracula && plain.Button != Solarized, $"no custom theme: the system accent again ({plain.Button})");
            Check(plain.Toggle.Contains(plain.Button!), "no custom theme: the switch is the system accent too");
        }
        finally
        {
            try { await c.Call("test.theme.apply", new { windowId, builtIn = "Default" }); } catch { }
        }
    }

    // Closing the shown tab left the outline on the closed document's headings (or empty) instead of the one shown next.
    private static async Task TC01(List<string> notes)
    {
        using var c = await Session("e2e TC01");
        var first = await Open(c, Fixture("tc01-a.md", "# Alpha one\n\n## Alpha two\n\nText\n"));
        var second = await Open(c, Fixture("tc01-b.md", "# Beta one\n\n## Beta two\n\n## Beta three\n\nText\n"));
        var windowId = await WindowIdOf(c, second);
        var window = await WindowOf(windowId, c);
        await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "outline" } });
        await Task.Delay(1500);
        List<string> Outline()
        {
            var names = new List<string>();
            foreach (System.Windows.Automation.AutomationElement e in Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), System.Windows.Automation.Condition.TrueCondition))
            {
                var n = Deep.Name(e);
                if ((n.StartsWith("Alpha") || n.StartsWith("Beta")) && e.Current.ControlType != System.Windows.Automation.ControlType.Document && !names.Contains(n)) names.Add(n);
            }
            return names;
        }
        try
        {
            var before = Outline();
            notes.Add("outline with tc01-b shown: " + string.Join(", ", before));
            Check(before.Contains("Beta three") && !before.Contains("Alpha two"), "the outline shows the shown tab's headings");
            var tab = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.TabItem))
                .Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault(t => t.Current.Name.Contains("tc01-b")) ?? throw new CaseFailed("no tc01-b tab");
            var close = Deep.All(tab, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button))
                .Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault() ?? throw new CaseFailed("no close button on the tab");
            await Activate(window);
            var r = close.Current.BoundingRectangle;
            SetCursorPos((int)(r.Left + r.Width / 2), (int)(r.Top + r.Height / 2));
            await Task.Delay(150);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
            await Task.Delay(1000);
            // With many tabs open (earlier cases leave theirs) the button can be scrolled out of the strip and the click
            // land on nothing: then it is pressed through UI Automation, as an assistive tool would.
            if (((JArray)(await c.Call("document.list", new { windowId }))["documents"]!).Any(d => (string)d["documentId"]! == second))
            {
                notes.Add("the click missed the close button; invoked");
                ((System.Windows.Automation.InvokePattern)close.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            }
            // The tab shown next is the window's choice (other cases may have left tabs open): its headings, from its
            // text, are what the outline must show - and none of the closed document's.
            var active = "";
            List<string> headings = new(), names = new();
            for (var i = 0; i < 30; i++)
            {
                await Task.Delay(200);
                active = (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;
                headings = ((string?)(await Get(c, active))["text"] ?? "").Split('\n').Where(l => l.StartsWith("#")).Select(l => l.TrimStart('#').Trim()).Where(h => h.Length > 0).Take(3).ToList();
                names = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), System.Windows.Automation.Condition.TrueCondition)
                    .Select(Deep.Name).ToList();
                if (active != second && headings.All(names.Contains) && !names.Contains("Beta three")) break;
            }
            notes.Add($"after closing tc01-b, shown {(active == first ? "tc01-a" : active)} with headings {string.Join(", ", headings)}; outline has them: {headings.All(names.Contains)}, has Beta three: {names.Contains("Beta three")}");
            Check(active != second, "another tab is shown");
            Check(headings.All(names.Contains) && !names.Contains("Beta three"), "the outline shows the shown document's headings, not the closed one's");
        }
        finally
        {
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = false } }); } catch { }
        }
    }

    // Three long documents; the first one clicked, then closed. The tab strip selects its neighbour (B) while the window
    // goes back to the tab used last (C): two switches in a row, two page loads, and the outline must end up as the
    // shown document's.
    private static async Task TC02(List<string> notes)
    {
        using var c = await Session("e2e TC02");
        string Long(string name) => string.Concat(Enumerable.Range(1, 100).Select(i => $"## {name} {i}\n\nText {i} of {name}.\n\n"));
        var a = await Open(c, Fixture("tc02-a.md", "# Apple\n\n" + Long("Apple")));
        var b = await Open(c, Fixture("tc02-b.md", "# Banana\n\n" + Long("Banana")));
        var cc = await Open(c, Fixture("tc02-c.md", "# Cherry\n\n" + Long("Cherry")));
        var windowId = await WindowIdOf(c, cc);
        var window = await WindowOf(windowId, c);
        await c.Call("window.setView", new { windowId, sidePane = new { open = true, page = "outline" } });
        await Task.Delay(1500);
        var root = System.Windows.Automation.AutomationElement.FromHandle(window);
        System.Windows.Automation.AutomationElement Tab(string name) => Deep.All(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.TabItem))
            .Cast<System.Windows.Automation.AutomationElement>().FirstOrDefault(t => t.Current.Name.Contains(name)) ?? throw new CaseFailed($"no {name} tab");
        void ShowTab(string name)
        {
            if (Tab(name).TryGetCurrentPattern(System.Windows.Automation.ScrollItemPattern.Pattern, out var scroll))
                try { ((System.Windows.Automation.ScrollItemPattern)scroll).ScrollIntoView(); } catch (InvalidOperationException) { }
        }
        void Click(System.Windows.Rect r, double fx = 0.3) { SetCursorPos((int)(r.Left + r.Width * fx), (int)(r.Top + r.Height / 2)); Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } }); }
        // The outline's first rows (the tree is virtualized; its top shows which document it is of).
        string Top() => string.Join(", ", Deep.All(root, System.Windows.Automation.Condition.TrueCondition)
            .Select(Deep.Name)
            .Where(n => n.StartsWith("Apple") || n.StartsWith("Banana") || n.StartsWith("Cherry")).Distinct().Take(3));
        async Task<string> Shown() => (string)((JArray)(await c.Call("window.list"))["windows"]!).First(w => (string)w["windowId"]! == windowId)["activeDocumentId"]!;
        try
        {
            await Activate(window);
            // With many tabs open (the edition's suite leaves more) the strip scrolls: tc02-a brought into view first, or
            // the click lands beside the window, on the desktop.
            ShowTab("tc02-a");
            notes.Add($"tc02-a at {Tab("tc02-a").Current.BoundingRectangle}, window {root.Current.BoundingRectangle}");
            Click(Tab("tc02-a").Current.BoundingRectangle);
            // A window just brought forward through a remote desktop session can take the first click as its activation:
            // once more if the tab did not come up (what is checked here is the outline after the close, below).
            if (!await Eventually(async () => await Shown() == a, 2000))
            {
                notes.Add("the first click on tc02-a did not bring it up; clicked again");
                await Activate(window);
                ShowTab("tc02-a");
                notes.Add($"tc02-a at {Tab("tc02-a").Current.BoundingRectangle}");
                Click(Tab("tc02-a").Current.BoundingRectangle);
                await Eventually(async () => await Shown() == a, 2000);
            }
            Check(await Shown() == a, "the click shows tc02-a");
            notes.Add("tc02-a shown, outline: " + Top());
            var close = Deep.All(Tab("tc02-a"), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.Button))
                .FirstOrDefault() ?? throw new CaseFailed("no close button");
            Click(close.Current.BoundingRectangle, 0.5);
            await Task.Delay(1000);
            if (((JArray)(await c.Call("document.list", new { windowId }))["documents"]!).Any(d => (string)d["documentId"]! == a))
            {
                notes.Add("the click missed the close button; invoked");
                ((System.Windows.Automation.InvokePattern)close.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            }
            string shownName = "", top = "";
            for (var i = 0; i < 40; i++)
            {
                await Task.Delay(250);
                var shown = await Shown();
                shownName = shown == b ? "Banana" : shown == cc ? "Cherry" : shown == a ? "Apple" : shown;
                top = Top();
                if (i > 8 && top.StartsWith(shownName)) break;
            }
            notes.Add($"after closing tc02-a: shown {shownName}, outline {top}");
            Check(top.Length > 0 && top.Split(", ").All(n => n.StartsWith(shownName)), $"the outline is the shown document's ({shownName}: {top})");
        }
        finally
        {
            try { await c.Call("window.setView", new { windowId, sidePane = new { open = false } }); } catch { }
        }
    }

    // An export that worked said nothing at all: the reader looked for the file to know whether it had.
    private static async Task EX02(List<string> notes)
    {
        using var c = await Session("e2e EX02");
        var id = await Open(c, Fixture("ex02.md", "# EX02\n\nExported.\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var before = (int)(await c.Call("test.settings.get", new { windowId, name = "AfterExport" }))["value"]!;
        async Task<string?> Notice() => (string?)(await c.Call("test.export.notice", new { windowId }))["path"];
        try
        {
            notes.Add($"after export at first: {before}");
            await c.Call("test.settings.set", new { windowId, name = "AfterExport", value = 1 });
            var path = Path.Combine(testRoot, "ex02.html");
            if (File.Exists(path)) File.Delete(path);
            await c.Call("test.export.run", new { windowId, type = "html", path });
            string? shown = null;
            for (var i = 0; i < 75 && !(File.Exists(path) && shown == path); i++) { await Task.Delay(200); shown = await Notice(); }
            var text = (string?)(await c.Call("test.export.notice", new { windowId }))["text"];
            notes.Add($"written: {File.Exists(path)}; notice: {text}");
            Check(File.Exists(path), "the export is written");
            Check(shown == path && text != null && text.Contains(path), "a notice says where");
            // The notice's frame has no automation peer (a Border); its text and buttons do.
            Check(FindIn(window, "ExportNoticeText") != null && FindIn(window, "ExportNoticeOpen") != null && FindIn(window, "ExportNoticeFolder") != null, "it is on the window, with buttons to open the file and its folder");
            var close = FindIn(window, "ExportNoticeClose") ?? throw new CaseFailed("no close button on the notice");
            ((System.Windows.Automation.InvokePattern)close.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            await Task.Delay(500);
            Check(await Notice() == null && FindIn(window, "ExportNoticeText") == null, "closed, it is gone");

            await c.Call("test.settings.set", new { windowId, name = "AfterExport", value = 0 });
            var quiet = Path.Combine(testRoot, "ex02-quiet.html");
            if (File.Exists(quiet)) File.Delete(quiet);
            await c.Call("test.export.run", new { windowId, type = "html", path = quiet });
            for (var i = 0; i < 75 && !File.Exists(quiet); i++) await Task.Delay(200);
            await Task.Delay(1500);
            Check(File.Exists(quiet), "with no action the export is still written");
            Check(await Notice() == null, "and no notice shows");
        }
        finally
        {
            try { await c.Call("test.settings.set", new { windowId, name = "AfterExport", value = before }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // Copy to path seemed not to work: the pictures were fetched one after another (the web addresses showed for many
    // seconds), with no referrer (a site with hotlink protection refused them, or answered with a page that was saved
    // as a .png), and an untitled document's pictures stayed in the default picture folder once it was saved elsewhere.
    private static async Task WP02(List<string> notes)
    {
        var png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAABAAAAAICAIAAAB/FOjAAAAAE0lEQVR4nGPQqDhBEmIY1UALDQCJj7QBup2ubwAAAABJRU5ErkJggg==");
        var server = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        server.Start();
        var port = ((System.Net.IPEndPoint)server.LocalEndpoint).Port;
        var site = $"http://127.0.0.1:{port}";
        var served = new List<string>();
        var serving = Task.Run(async () =>
        {
            while (true)
            {
                System.Net.Sockets.TcpClient client;
                try { client = await server.AcceptTcpClientAsync(); } catch { return; }
                _ = Task.Run(async () =>
                {
                    using (client)
                    {
                        var stream = client.GetStream();
                        var reader = new StreamReader(stream);
                        var request = await reader.ReadLineAsync() ?? "";
                        string referrer = "", line;
                        while (!string.IsNullOrEmpty(line = await reader.ReadLineAsync()))
                            if (line.StartsWith("Referer:", StringComparison.OrdinalIgnoreCase)) referrer = line.Substring(8).Trim();
                        var path = request.Split(' ').Skip(1).FirstOrDefault() ?? "";
                        lock (served) served.Add($"{path} referrer={referrer}");
                        string status = "200 OK", type = "image/png";
                        var body = png;
                        if (path == "/guarded.png" && !referrer.StartsWith(site + "/article/")) { status = "403 Forbidden"; type = "text/plain"; body = Encoding.ASCII.GetBytes("hotlink"); }
                        // As cnBeta's CDN: refused whenever a referrer is sent that it does not like - here, any.
                        if (path == "/bare.png" && referrer.Length > 0) { status = "403 Forbidden"; type = "text/plain"; body = Encoding.ASCII.GetBytes("hotlink"); }
                        if (path == "/login.png") { type = "text/html"; body = Encoding.ASCII.GetBytes("<html><body>Please sign in</body></html>"); }
                        await Task.Delay(1500);
                        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n"));
                        await stream.WriteAsync(body);
                    }
                });
            }
        });
        using var c = await Session("e2e WP02");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var pictures = Path.Combine(testRoot, "wp02-pictures");
        var saved = Path.Combine(testRoot, "wp02-saved");
        foreach (var d in new[] { pictures, saved }) if (Directory.Exists(d)) Directory.Delete(d, true);
        var pictureFolderBefore = (string?)(await c.Call("test.settings.get", new { windowId, name = "DefaultImageBasePath" }))["value"];
        var id = (string)(await c.Call("document.create", new { text = "# WP02\n\n" }))["documentId"]!;
        var fragment = $"<p><img src=\"{site}/guarded.png\" alt=\"guarded\"></p><p><img src=\"{site}/login.png\" alt=\"login\"></p>"
            + $"<p><img src=\"{site}/one.png\" alt=\"one\"></p><p><img src=\"{site}/two.png\" alt=\"two\"></p><p><img src=\"{site}/three.png\" alt=\"three\"></p>"
            + $"<p><img src=\"{site}/bare.png\" alt=\"bare\"></p>";
        var html = $"Version:0.9\r\nStartHTML:0\r\nEndHTML:0\r\nStartFragment:0\r\nEndFragment:0\r\nSourceURL:{site}/article/page.html\r\n<html><body><!--StartFragment-->{fragment}<!--EndFragment--></body></html>";
        try
        {
            // An untitled document's pictures go to the default picture folder: one of this run's, not the user's.
            await c.Call("test.settings.set", new { windowId, name = "DefaultImageBasePath", value = pictures });
            await c.Call("test.images.webAction", new { windowId, action = "copy", path = "./images" });
            await c.Call("document.focus", new { documentId = id });
            await c.Call("test.editor.focus", new { windowId });
            var started = DateTime.Now;
            var pasting = c.Call("test.paste.html", new { windowId, html });
            // The picture that is not one is said in a dialog once the others are in.
            var (_, said) = await PressDialogButton(c, windowId, DialogButton.Close, 20000);
            await pasting;
            var took = (DateTime.Now - started).TotalSeconds;
            string text = "";
            await Eventually(async () => (text = (string)(await Get(c, id))["text"]!).Contains("](./images/"), 5000);
            notes.Add($"took {took:0.0}s; said: {said?.Replace("\n", " | ")}");
            notes.Add("text: " + text.Replace("\n", "\\n"));
            notes.Add("served: " + string.Join(", ", served));
            Check(!text.Contains($"{site}/guarded.png") && served.Any(x => x.StartsWith("/guarded.png referrer=" + site + "/article/page.html")), "the protected picture is fetched with the page as referrer and copied");
            Check(text.Contains($"]({site}/login.png)") && said != null && said.Contains("login.png") && said.Contains("not a picture"), "a page that is not a picture keeps its web address and is said");
            Check(!text.Contains($"{site}/bare.png"), "a picture refused with the page as referrer is fetched again with none (cnBeta's)");
            Check(!text.Contains($"{site}/one.png") && !text.Contains($"{site}/two.png") && !text.Contains($"{site}/three.png"), "the others are copied");
            Check(took < 7, $"six pictures of 1.5 s each are fetched together, not one after another (9 s and more) ({took:0.0}s)");
            var inPictures = Directory.Exists(Path.Combine(pictures, "images")) ? Directory.GetFiles(Path.Combine(pictures, "images")).Length : 0;
            Check(inPictures == 5, $"untitled, its five pictures are in the default picture folder ({inPictures})");

            // Saved into a folder of its own: the pictures come along, so ./images/... still points at them.
            var file = Path.Combine(saved, "wp02.md");
            Directory.CreateDirectory(saved);
            var result = (string?)(await c.Call("test.file.saveAs", new { windowId, path = file }))["path"];
            var along = Directory.Exists(Path.Combine(saved, "images")) ? Directory.GetFiles(Path.Combine(saved, "images")).Select(Path.GetFileName).ToList() : new List<string?>();
            var referenced = System.Text.RegularExpressions.Regex.Matches(text, @"\]\(\./images/([^)]+)\)").Select(m => m.Groups[1].Value).ToList();
            notes.Add($"saved as {result}; images beside it: {string.Join(", ", along)}");
            Check(result == file && File.Exists(file), "the untitled document is saved where asked");
            Check(referenced.Count == 5 && referenced.All(r => along.Contains(r)), "every picture it points at is beside it now");
        }
        finally
        {
            try { await c.Call("test.images.webAction", new { windowId, action = "none" }); } catch { }
            try { if (pictureFolderBefore != null) await c.Call("test.settings.set", new { windowId, name = "DefaultImageBasePath", value = pictureFolderBefore }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
            server.Stop();
        }
    }

    // Chosen on Settings > General, the file startup action was not there after the next start (the file had no
    // FileStartupAction at all), while the theme and font chosen the same day were.
    private static async Task SE01(List<string> notes)
    {
        using var c = await Session("e2e SE01");
        var windowId = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]["windowId"]!;
        var window = await WindowOf(windowId, c);
        string? Stored()
        {
            var file = JObject.Parse(File.ReadAllText(Path.Combine(testRoot, "data", "Settings.json")));
            return file["FileStartupAction"]?.ToString();
        }
        var before = (int)(await c.Call("test.settings.get", new { windowId, name = "FileStartupAction" }))["value"]!;
        try
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings/General" });
            await Activate(window);
            var combo = FindIn(window, "FileStartupAction");
            if (combo == null)
            {
                // Inside the startup action's expander, built only once it is opened.
                // Its title in either interface language, clicked as a person would (the expander itself has no name).
                var title = FindNamed(window, "启动操作") ?? FindNamed(window, "Startup");
                notes.Add("startup action title: " + (title == null ? "not found" : "found"));
                // The expander is the nearest element above the title that opens and closes.
                var walker = System.Windows.Automation.TreeWalker.ControlViewWalker;
                for (var node = title; node != null; node = walker.GetParent(node))
                {
                    if (node.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern, out var open))
                    {
                        notes.Add($"expander: {node.Current.ControlType.ProgrammaticName} '{node.Current.Name}'");
                        ((System.Windows.Automation.ExpandCollapsePattern)open).Expand();
                        break;
                    }
                }
                await Task.Delay(800);
                var combos = Deep.All(System.Windows.Automation.AutomationElement.FromHandle(window), new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ComboBox))
                    .Cast<System.Windows.Automation.AutomationElement>().ToList();
                notes.Add("combo boxes: " + string.Join(", ", combos.Select(x => $"'{x.Current.AutomationId}'/'{x.Current.Name}'")));
                // The first one in the expander is the file's (an automation id once the host has it).
                combo = FindIn(window, "FileStartupAction") ?? combos.FirstOrDefault() ?? throw new CaseFailed("no file startup action box");
            }
            ((System.Windows.Automation.ExpandCollapsePattern)combo.GetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern)).Expand();
            await Task.Delay(500);
            var items = Deep.All(combo, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ListItem))
                .Cast<System.Windows.Automation.AutomationElement>().ToList();
            notes.Add("items: " + string.Join(", ", items.Select(i => i.Current.Name)));
            Check(items.Count == 3, "three file startup actions are offered");
            // The last one: restore the session (as the reader chose).
            ((System.Windows.Automation.SelectionItemPattern)items[2].GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern)).Select();
            await Task.Delay(300);
            try { ((System.Windows.Automation.ExpandCollapsePattern)combo.GetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern)).Collapse(); } catch { }
            var model = 0;
            string? stored = null;
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(200);
                model = (int)(await c.Call("test.settings.get", new { windowId, name = "FileStartupAction" }))["value"]!;
                stored = Stored();
                if (model == 2 && stored == "2") break;
            }
            notes.Add($"after choosing it: settings model {model}, Settings.json {stored ?? "(none)"}");
            Check(model == 2, "the settings take the choice");
            Check(stored == "2", "and the settings file holds it");

            // The two home page switches below the startup rows: each turned and back, the file following.
            foreach (var name in new[] { "ShowHomePage", "ShowHomeOnNewTab" })
            {
                var was = (bool)(await c.Call("test.settings.get", new { windowId, name }))["value"]!;
                var toggle = FindIn(window, name) ?? throw new CaseFailed($"no {name} switch in the startup expander");
                foreach (var want in new[] { !was, was })
                {
                    ((System.Windows.Automation.TogglePattern)toggle.GetCurrentPattern(System.Windows.Automation.TogglePattern.Pattern)).Toggle();
                    string? inFile = null;
                    for (var i = 0; i < 20; i++)
                    {
                        await Task.Delay(200);
                        inFile = JObject.Parse(File.ReadAllText(Path.Combine(testRoot, "data", "Settings.json")))[name]?.ToString();
                        if (inFile != null && bool.Parse(inFile) == want) break;
                    }
                    notes.Add($"{name} turned to {want}: Settings.json {inFile ?? "(none)"}");
                    Check(inFile != null && bool.Parse(inFile) == want, $"the settings file holds {name} = {want}");
                }
            }

            // Leaving the settings page (back to the document) keeps it.
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            await Task.Delay(1000);
            notes.Add("after leaving the settings page: Settings.json " + (Stored() ?? "(none)"));
            Check(Stored() == "2", "leaving the settings page keeps it in the file");
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            try { await c.Call("test.settings.set", new { windowId, name = "FileStartupAction", value = before }); } catch { }
        }
    }

    // Resize table showed 4 rows and 3 columns whatever the table was, and Cancel broke the page's handling of it.
    private static async Task TB01(List<string> notes)
    {
        using var c = await Session("e2e TB01");
        const string text0 = "# TB01\n\n| a | b |\n| --- | --- |\n| 1 | 2 |\n| 3 | 4 |\n";
        var id = await Open(c, Fixture("tb01.md", text0));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        IEnumerable<System.Windows.Automation.AutomationElement> HostElements(System.Windows.Automation.ControlType type)
        {
            foreach (System.Windows.Automation.AutomationElement top in System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children,
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ProcessIdProperty, hostPid)))
                foreach (System.Windows.Automation.AutomationElement e in Deep.All(top, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, type)))
                    yield return e;
        }
        List<System.Windows.Automation.AutomationElement> NumberBoxes() => HostElements(System.Windows.Automation.ControlType.Edit)
            .Where(e => e.TryGetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern, out _) && !e.Current.IsOffscreen).ToList();
        string Value(System.Windows.Automation.AutomationElement e) => ((System.Windows.Automation.ValuePattern)e.GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)).Current.Value;
        void Press(string zh, string en)
        {
            var button = HostElements(System.Windows.Automation.ControlType.Button).FirstOrDefault(b => b.Current.Name == zh || b.Current.Name == en) ?? throw new CaseFailed($"no {en} button");
            ((System.Windows.Automation.InvokePattern)button.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
        }
        // The caret in the table's first body cell (the toolbar shows while it is in the table), then the toolbar's
        // Resize table.
        async Task<List<System.Windows.Automation.AutomationElement>> OpenDialog()
        {
            // A click in the cell, as a hand does it: the pointer moved there first, then pressed and released. Tried
            // again when the toolbar does not show (a first click in a window can go to bringing it forward).
            bool? clicked = false;
            for (var attempt = 0; attempt < 3 && clicked != true; attempt++)
            {
                await Activate(window);
                // The page may not have drawn the table yet (the eval answers null then): asked again until it has.
                JToken at = JValue.CreateNull();
                for (var wait = 0; wait < 25 && at.Type != JTokenType.Object; wait++)
                {
                    if (wait > 0) await Task.Delay(200);
                    at = (await c.Call("test.editor.eval", new { windowId, script = "(() => { const td = document.querySelector('#ag-editor-id table tbody td'); if (!td) return null; const r = td.getBoundingClientRect(); return { x: Math.round(r.left + r.width / 2), y: Math.round(r.top + r.height / 2) } })()" }))["result"] ?? JValue.CreateNull();
                }
                if (at.Type != JTokenType.Object) throw new CaseFailed("the table's first cell is not on the page");
                var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
                SetProcessDpiAwarenessContext(new IntPtr(-4));
                SetCursorPos((int)screen["x"]! - 6, (int)screen["y"]!);
                for (var i = 0; i < 3; i++) { await Task.Delay(60); Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = 2, dy = 0, dwFlags = 0x0001 } } }); }
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } });
                await Task.Delay(60);
                Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
                await Task.Delay(800);
                clicked = (bool?)(await c.Call("test.editor.eval", new { windowId, script = "(() => { const b = document.querySelector('[data-label=\"table\"]'); if (!b) return false; b.dispatchEvent(new MouseEvent('click', { bubbles: true })); return true })()" }))["result"];
            }
            Check(clicked == true, "the table toolbar has Resize table");
            List<System.Windows.Automation.AutomationElement> boxes = new();
            for (var i = 0; i < 30 && boxes.Count < 2; i++) { await Task.Delay(200); boxes = NumberBoxes(); }
            Check(boxes.Count >= 2, $"the Resize table dialog shows its two number boxes ({boxes.Count})");
            return boxes;
        }
        var shown = await OpenDialog();
        var values = shown.Select(Value).ToList();
        notes.Add("the dialog shows: " + string.Join(", ", values));
        Check(values.Count >= 2 && values[0].StartsWith("3") && values[1].StartsWith("2"), $"the dialog starts from the table's own size, 3 rows (the header counted) and 2 columns ({string.Join(", ", values)})");

        Press("取消", "Cancel");
        await Task.Delay(800);
        var afterCancel = (string)(await Get(c, id))["text"]!;
        Check(afterCancel == text0, $"Cancel leaves the table as it was ({JsonConvert.SerializeObject(afterCancel)})");

        // Again, with a row more, and OK.
        shown = await OpenDialog();
        ((System.Windows.Automation.ValuePattern)shown[0].GetCurrentPattern(System.Windows.Automation.ValuePattern.Pattern)).SetValue("4");
        // A number box takes what was typed when it loses the focus: the other box takes it before OK.
        shown[1].SetFocus();
        await Task.Delay(400);
        Press("确定", "OK");
        string text = "";
        for (var i = 0; i < 20 && text.Split('\n').Count(l => l.StartsWith("|")) != 5; i++) { await Task.Delay(200); text = (string)(await Get(c, id))["text"]!; }
        notes.Add("after OK: " + JsonConvert.SerializeObject(text));
        Check(text.Split('\n').Count(l => l.StartsWith("|")) == 5, "OK with 4 rows gives the table a fourth row (5 lines with the delimiter row)");
    }

    // Reading mode, as a reader uses it: Ctrl+Z after an edit, Ctrl+A, a right-click on the text, copy as plain text
    // from the menu. Undo replaced the document from the host's history even there; Copy stayed disabled whatever was
    // selected (the page reported no selection without a caret); select-all selected nothing.
    private static async Task RD01(List<string> notes)
    {
        using var c = await Session("e2e RD01");
        // A picture in a folder with a Chinese name (Word showed none whose address was percent-encoded) and an SVG (Word
        // shows no SVG from pasted HTML: it goes in as PNG).
        // And one whose name has a space, written in angle brackets: the editor drew it as an empty picture.
        var path = Fixture("rd01.md", "# RD01 **bold**\n\nAlpha *beta* ![pic](图片/流程图.png) ![svg](rd01.svg) ![sp](<带 空格.png>).\n");
        var picture = Path.Combine(Path.GetDirectoryName(path)!, "图片", "流程图.png");
        Directory.CreateDirectory(Path.GetDirectoryName(picture)!);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(path)!, "rd01.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"30\" height=\"20\"><rect width=\"30\" height=\"20\" fill=\"red\"/></svg>");
        // A real picture, drawn in the page (its <img> is what Copy turns into HTML).
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        File.Copy(picture, Path.Combine(Path.GetDirectoryName(path)!, "带 空格.png"), true);
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        async Task Probe(string when) => notes.Add($"basePath {when}: " + (await c.Call("test.editor.eval", new { windowId, script = "String(window.basePath) + ' | ' + document.querySelectorAll('#ag-editor-id img').length + ' img' + ' | drawn: ' + [...document.querySelectorAll('#ag-editor-id img')].map(i => i.src).join(', ') + ' | failed: ' + [...document.querySelectorAll('#ag-editor-id .ag-image-fail')].map(e => e.getAttribute('data-raw')).join(', ')" }))["result"]);
        await Task.Delay(1000);
        await Probe("after open");
        await TypeInto(c, id, "X");
        await WaitForPage(c, id, t => t.Contains('X'), "the keystroke");
        await Task.Delay(500);
        var edited = (string)(await Get(c, id))["text"]!;
        await Probe("after typing");
        var window = await WindowOf(windowId, c);
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = true });
            await Task.Delay(800);
            await Probe("in reading mode");
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(200);
            Keys(("ctrl", (ushort)0x5A));
            await Task.Delay(1000);
            var afterUndo = (string)(await Get(c, id))["text"]!;
            Check(afterUndo == edited, $"Ctrl+Z in reading mode leaves the document as it was (expected {JsonConvert.SerializeObject(edited)}, got {JsonConvert.SerializeObject(afterUndo)})");
            // Edit > Undo, clicked the way a screen reader clicks it: this one went to the history directly.
            await InvokeMenuBarItem(window, "UndoItem");
            await Task.Delay(1000);
            Check((string)(await Get(c, id))["text"]! == edited, "Edit > Undo in reading mode leaves the document as it was");
            // The keyboard back to the page after the menu bar had it.
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            // An automation client's undo is a write, which reading mode allows.
            await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id) });
            Check(!((string)(await Get(c, id))["text"]!).Contains('X'), "document.undo in reading mode still undoes");
            await c.Call("document.redo", new { documentId = id, baseRevision = await Revision(c, id) });
            Check((string)(await Get(c, id))["text"]! == edited, "document.redo puts it back");
            await Task.Delay(800);
            await Probe("after the redo");
            Check(notes[^1].Contains(" 3 img") && !notes[^1].Contains("undefined"), "after a redo the pictures are still drawn (the page kept the document's folder)");

            Keys(("ctrl", (ushort)0x41));
            await Task.Delay(500);
            var selected = (string?)(await c.Call("test.editor.eval", new { windowId, script = "getSelection().toString()" }))["result"];
            Check(selected?.Contains("Alpha") == true, $"Ctrl+A selects the document (selected {JsonConvert.SerializeObject(selected)})");

            var menu = await ContextMenuAt(c, windowId, window, "#ag-editor-id p");
            notes.Add("reading mode menu: " + string.Join(", ", menu.Select(m => m.Key + (m.Value.Current.IsEnabled ? "" : " (disabled)"))));
            foreach (var editing in new[] { "UndoItem", "CutItem", "PasteItem", "DeleteItem", "MenuFormatItem" })
                Check(!menu.ContainsKey(editing), $"no {editing} in reading mode");
            Check(menu.TryGetValue("CopyItem", out var copy) && copy.Current.IsEnabled, "Copy is there and enabled");
            Check(menu.TryGetValue("SelectAllItem", out _), "Select all is there");
            // In the Copy As submenu since 2026-11-11 (the menu report's M06): opened to reach it.
            Check(menu.TryGetValue("CopyAsSubItem", out var copyAs), "Copy As is there");
            if (copyAs!.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern, out var expand))
                ((System.Windows.Automation.ExpandCollapsePattern)expand).Expand();
            System.Windows.Automation.AutomationElement? plain = null;
            await Eventually(() => Task.FromResult((plain = FindAnywhereInHost(window, "CopyAsPlainTextItem")) != null), 3000, 100);
            Check(plain != null && plain.Current.IsEnabled, "Copy as plain text is there and enabled");
            ((System.Windows.Automation.InvokePattern)plain!.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            string? clip = null;
            for (var i = 0; i < 30 && clip?.Contains("Alpha") != true; i++) { await Task.Delay(100); clip = ClipboardText(); }
            Check(clip == "RD01 bold\n\nAlpha beta pic svg sp.X", $"copy as plain text: the text without Markdown (clipboard {JsonConvert.SerializeObject(clip)})");

            // Copy puts the copy on the clipboard twice: formatted (HTML, for Word and mail) and as Markdown text. The text
            // used to replace the HTML, so Copy was Copy as Markdown.
            var again = await ContextMenuAt(c, windowId, window, "#ag-editor-id p");
            ((System.Windows.Automation.InvokePattern)again["CopyItem"].GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            string? markdown = null;
            for (var i = 0; i < 30 && markdown?.Contains("**bold**") != true; i++) { await Task.Delay(100); markdown = ClipboardText(); }
            var html = ClipboardHtml();
            notes.Add("Copy: text " + JsonConvert.SerializeObject(markdown) + ", HTML " + JsonConvert.SerializeObject(html?.Length > 300 ? html[..300] : html));
            Check(markdown?.Contains("**bold**") == true && markdown.Contains("Alpha *beta*"), "Copy: the text is the Markdown");
            Check(html?.Contains("<strong>bold</strong>") == true, "Copy: the formatted copy (HTML) is there too");
            // Word and mail have no document folder: a relative image showed as an empty frame there.
            var fileUrl = "file:///" + picture.Replace('\\', '/');
            Check(html?.Contains($"src=\"{fileUrl}\"") == true, $"Copy: the picture in the HTML is at its file address, its name as it is ({fileUrl})");
            Check(html?.Contains("src=\"data:image/png;base64,") == true && html.Contains("width=\"30\"") && !html.Contains(".svg"), "Copy: the SVG is in the HTML as a PNG of its size");
            Check(markdown?.Contains("![pic](图片/流程图.png) ![svg](rd01.svg) ![sp](<带 空格.png>)") == true, "Copy: the Markdown keeps the pictures as written");
            // The copy pasted into Word itself, where it is read (only where Word is installed).
            if (PasteIntoWord(Path.GetDirectoryName(path)!) is { } word)
            {
                notes.Add($"Word: {word.shapes} picture(s) pasted, {word.media} embedded; {word.detail}");
                // All three are pictures in the document (type 3), the SVG at the size it is shown at (30x20 px), not at
                // its PNG's twice as many pixels. The two PNGs are the same file, which Word embeds once.
                // Sizes within 0.2 pt: Word's point sizes follow the display's scale (hp gave 0.9 and 22.6x15.1 where w10 gives 0.8 and 22.5x15).
                var sizes = System.Text.RegularExpressions.Regex.Matches(word.detail ?? "", @"type 3 ([\d.]+)x([\d.]+)pt").Select(m => (W: double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), H: double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture))).ToList();
                // Decimal values at the inclusive boundary (0.8 - 0.6) exceed 0.2 by floating-point roundoff.
                bool Near(int i, double w, double h) => i < sizes.Count && Math.Abs(sizes[i].W - w) <= 0.2 + 1e-9 && Math.Abs(sizes[i].H - h) <= 0.2 + 1e-9;
                Check(sizes.Count == 3 && Near(0, 0.8, 0.8) && Near(1, 22.5, 15) && Near(2, 0.8, 0.8) && word.media == 2, "Word: every picture of the copy is in the pasted document, the SVG at its size");
            }
            else
                notes.Add("Word: not installed, not tried");

            // The visual editor keeps its editing commands.
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
            await Task.Delay(800);
            var visual = await ContextMenuAt(c, windowId, window, "#ag-editor-id p");
            notes.Add("visual mode menu: " + string.Join(", ", visual.Keys));
            Check(visual.ContainsKey("UndoItem") && visual.ContainsKey("CutItem") && visual.ContainsKey("PasteItem") && visual.ContainsKey("CopyAsSubItem"), "the visual editor's menu has undo, cut, paste and Copy As (plain text in it since 2026-11-11)");
            Send(Key(0x1B, false), Key(0x1B, true));
            await Task.Delay(300);

            // Pasted back into the document, the copy is the Markdown it was copied as (not its HTML turned back).
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(200);
            Send(Key(0x11, false), Key(0x23, false), Key(0x23, true), Key(0x11, true));
            Keys((ushort)0x0D, ("ctrl", (ushort)0x56));
            string pasted = "";
            for (var i = 0; i < 30 && pasted.Split("Alpha").Length < 3; i++) { await Task.Delay(200); pasted = (string)(await Get(c, id))["text"]!; }
            notes.Add("after the paste: " + JsonConvert.SerializeObject(pasted));
            notes.Add("page after the paste: " + (await c.Call("test.editor.eval", new { windowId, script = "document.getElementById('ag-editor-id').innerHTML.replace(/<svg[\\s\\S]*?<\\/svg>/g, '').slice(0, 1500)" }))["result"]);
            Check(pasted.Split("**bold**").Length == 3 && pasted.Split("Alpha *beta*").Length == 3 && !pasted.Contains("<img") && !pasted.Contains("<h1"),
                "pasting the copy back gives the Markdown it was copied as");
        }
        finally
        {
            Send(Key(0x1B, false), Key(0x1B, true));
            await c.Call("test.settings.set", new { windowId, name = "ReadOnly", value = false });
        }
    }

    /// <summary>
    /// Right-clicks the first element matching the selector (a real click, at its left part) and returns the context
    /// menu's items by automation id (their x:Name), read the way a screen reader reads them. Collapsed items are not
    /// there. Where the page point is on screen comes from the test host (test.editor.screenPoint), in physical pixels.
    /// <paramref name="awaiting"/>: an item that loads with what the page says of the click (x:Load), waited for as
    /// Select all is - for up to the same three seconds; the items are returned without it when it does not come.
    /// </summary>
    private static async Task<Dictionary<string, System.Windows.Automation.AutomationElement>> ContextMenuAt(Client c, string windowId, IntPtr window, string selector, string? awaiting = null)
    {
        await Activate(window);
        var at = (await c.Call("test.editor.eval", new { windowId, script = $"(() => {{ const r = document.querySelector({JsonConvert.ToString(selector)}).getBoundingClientRect(); return {{ x: Math.round(r.left + 20), y: Math.round(r.top + r.height / 2) }} }})()" }))["result"]!;
        var screen = await c.Call("test.editor.screenPoint", new { windowId, x = (int)at["x"]!, y = (int)at["y"]! });
        // Physical pixels: the driver must not be scaled by Windows (a no-op when it already is DPI-aware).
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        SetCursorPos((int)screen["x"]! - 2, (int)screen["y"]!);
        // As a mouse does it: the pointer moves onto the text (the window's XAML sees it arrive; a cursor that was
        // only put there opened no menu), then the button goes down and, a moment later, up.
        for (var i = 0; i < 2; i++)
        {
            await Task.Delay(60);
            Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dx = 1, dy = 0, dwFlags = 0x0001 } } });
        }
        await Task.Delay(150);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0008 } } });
        await Task.Delay(80);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0010 } } });
        var items = new Dictionary<string, System.Windows.Automation.AutomationElement>();
        var menuItem = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuItem);
        for (var i = 0; i < 30 && !(items.ContainsKey("SelectAllItem") && (awaiting == null || items.ContainsKey(awaiting))); i++)
        {
            await Task.Delay(100);
            items.Clear();
            // The menu may be a popup window of its own: every top-level window of the test host is searched.
            var roots = new List<System.Windows.Automation.AutomationElement> { System.Windows.Automation.AutomationElement.FromHandle(window) };
            foreach (System.Windows.Automation.AutomationElement top in System.Windows.Automation.AutomationElement.RootElement.FindAll(System.Windows.Automation.TreeScope.Children,
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ProcessIdProperty, hostPid)))
                if (top.Current.NativeWindowHandle != window.ToInt32()) roots.Add(top);
            foreach (var root in roots)
            {
                foreach (System.Windows.Automation.AutomationElement item in Deep.All(root, menuItem))
                    if (item.Current.AutomationId is { Length: > 0 } name) items[name] = item;
                // The format row is a control of its own, not a menu item.
                if (Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "MenuFormatItem")) is { } format)
                    items["MenuFormatItem"] = format;
            }
        }
        if (!items.ContainsKey("SelectAllItem"))
            throw new CaseFailed($"the context menu did not open at {screen.ToString(Formatting.None)} (or has no Select all; found {string.Join(", ", items.Keys)}); screen: {Screenshot("context-menu-" + DateTime.Now.ToString("HHmmss"))}");
        return items;
    }

    /// <summary>
    /// Invokes a menu bar command by its automation id (x:Name): each menu is opened until the one holding it. A
    /// disabled item is not invoked (UI Automation refuses it), which is fine for a check that it changes nothing.
    /// </summary>
    /// <summary>Why the last InvokeMenuBarItem did not invoke its item ("disabled", "not found"), or null when it did.</summary>
    private static string? lastMenuBarItemSkipped;

    /// <param name="submenu">The automation id of the submenu holding the item (Edit > Marks): opened first, its items exist
    /// only once it is.</param>
    private static async Task InvokeMenuBarItem(IntPtr window, string automationId, bool escapeAfter = true, string? submenu = null)
    {
        var invoked = false;
        lastMenuBarItemSkipped = null;
        var root = System.Windows.Automation.AutomationElement.FromHandle(window);
        var menuItem = new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuItem);
        var bar = Deep.First(root, new System.Windows.Automation.AndCondition(
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.MenuBar),
            // Not the window's system menu bar (one item, System), which a WinUI 3 window also shows.
            new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.FrameworkIdProperty, "XAML")))
            ?? throw new CaseFailed("no menu bar in the window");
        try
        {
            foreach (System.Windows.Automation.AutomationElement top in bar.FindAll(System.Windows.Automation.TreeScope.Children, menuItem))
            {
                if (!top.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern, out var topPattern)) continue;
                ((System.Windows.Automation.ExpandCollapsePattern)topPattern).Expand();
                await Task.Delay(400);
                if (submenu != null)
                {
                    var sub = Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, submenu));
                    if (sub != null && sub.TryGetCurrentPattern(System.Windows.Automation.ExpandCollapsePattern.Pattern, out var subPattern))
                    {
                        ((System.Windows.Automation.ExpandCollapsePattern)subPattern).Expand();
                        await Task.Delay(400);
                    }
                }
                var item = Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, automationId));
                if (item == null)
                {
                    ((System.Windows.Automation.ExpandCollapsePattern)topPattern).Collapse();
                    await Task.Delay(200);
                    continue;
                }
                if (item.Current.IsEnabled)
                {
                    // A toggle item (the Paragraph menu's Table, Quote) has no Invoke pattern: clicked, as a person does.
                    if (item.TryGetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern, out var invoke)) ((System.Windows.Automation.InvokePattern)invoke).Invoke();
                    else
                    {
                        await ClickInPopup(window, item);
                        // The menu still open a moment after: the click did not reach the entry (said in lastPopupClick).
                        await Task.Delay(300);
                        try { if (!item.Current.IsOffscreen) lastPopupClick += $" - the menu still open after the click, the entry at {item.Current.BoundingRectangle}"; } catch { }
                    }
                    invoked = true;
                }
                else lastMenuBarItemSkipped = "disabled";
                return;
            }
            lastMenuBarItemSkipped = "not found";
            throw new CaseFailed($"no menu holds {automationId}");
        }
        finally
        {
            await Task.Delay(200);
            // Menus left open are closed - unless the caller wants what the command opened (a dialog) left alone.
            if (escapeAfter || !invoked)
                for (var i = 0; i < 2; i++) { Send(Key(0x1B, false), Key(0x1B, true)); await Task.Delay(150); }
        }
    }

    /// <summary>
    /// Pastes the clipboard into a new document of a Word of its own (hidden), saves it as .docx in the folder given and
    /// counts the pictures in it and the picture files embedded in the .docx (a picture Word could not load is none), the
    /// equations (OMath: what Word made of a formula it can edit) and its tables: each one's rows, columns and first row's
    /// cell texts joined with "|". Null where Word is not installed. A Word already running is left alone: when the new
    /// instance turns out to be that one, only the document made here is closed.
    /// </summary>
    private static (int shapes, int media, string detail, int equations, List<(int rows, int columns, string header)> tables)? PasteIntoWord(string folder)
    {
        var type = Type.GetTypeFromProgID("Word.Application");
        if (type == null) return null;
        var before = Process.GetProcessesByName("WINWORD").Select(p => p.Id).ToHashSet();
        dynamic word = Activator.CreateInstance(type)!;
        var own = Process.GetProcessesByName("WINWORD").Any(p => !before.Contains(p.Id));
        dynamic? document = null;
        try
        {
            if (own) word.Visible = false;
            document = word.Documents.Add();
            document.Content.Paste();
            int shapes = document.InlineShapes.Count;
            var detail = new List<string>();
            for (var i = 1; i <= shapes; i++)
            {
                var shape = document.InlineShapes[i];
                detail.Add($"type {(int)shape.Type} {(double)shape.Width:0.#}x{(double)shape.Height:0.#}pt");
            }
            int equations = document.OMaths.Count;
            var tables = new List<(int rows, int columns, string header)>();
            for (var i = 1; i <= (int)document.Tables.Count; i++)
            {
                var table = document.Tables[i];
                // A cell's text ends with "\r\a" (Word's end-of-cell mark); a row's with one more.
                string first = table.Rows[1].Range.Text;
                var header = string.Join("|", first.Split("\r\a").Select(t => t.Trim()).Where(t => t.Length > 0));
                tables.Add(((int)table.Rows.Count, (int)table.Columns.Count, header));
            }
            var file = Path.Combine(folder, "word-paste.docx");
            document.SaveAs2(file, 16);
            document.Close(0);
            document = null;
            using var zip = System.IO.Compression.ZipFile.OpenRead(file);
            var media = zip.Entries.Count(e => e.FullName.StartsWith("word/media/"));
            return (shapes, media, string.Join(", ", detail), equations, tables);
        }
        finally
        {
            if (document != null) document.Close(0);
            if (own) word.Quit(0);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(word);
        }
    }

    /// <summary>The clipboard's HTML (the "HTML Format" a formatted copy carries, header included); null when there is none.</summary>
    private static string? ClipboardHtml()
    {
        var format = RegisterClipboardFormat("HTML Format");
        for (var i = 0; i < 10 && !OpenClipboard(IntPtr.Zero); i++) Thread.Sleep(50);
        try
        {
            var handle = GetClipboardData(format);
            if (handle == IntPtr.Zero) return null;
            var pointer = GlobalLock(handle);
            try { return Marshal.PtrToStringUTF8(pointer); }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }

    /// <summary>The clipboard's text (CF_UNICODETEXT), line endings as "\n"; null when there is none.</summary>
    private static string? ClipboardText()
    {
        for (var i = 0; i < 10 && !OpenClipboard(IntPtr.Zero); i++) Thread.Sleep(50);
        try
        {
            var handle = GetClipboardData(13);
            if (handle == IntPtr.Zero) return null;
            var pointer = GlobalLock(handle);
            try { return Marshal.PtrToStringUni(pointer)?.Replace("\r\n", "\n"); }
            finally { GlobalUnlock(handle); }
        }
        finally { CloseClipboard(); }
    }

    [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr owner);
    [DllImport("user32.dll")] private static extern bool CloseClipboard();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
    /// <summary>The clipboard's text set (CF_UNICODETEXT): a known value before a copy, so a copy that did nothing shows.</summary>
    private static void SetClipboardText(string text)
    {
        for (var i = 0; i < 10 && !OpenClipboard(IntPtr.Zero); i++) Thread.Sleep(50);
        try
        {
            EmptyClipboard();
            var bytes = (text.Length + 1) * 2;
            var memory = GlobalAlloc(0x0002, (UIntPtr)bytes);
            var pointer = GlobalLock(memory);
            try { Marshal.Copy((text + "\0").ToCharArray(), 0, pointer, text.Length + 1); }
            finally { GlobalUnlock(memory); }
            SetClipboardData(13, memory);
        }
        finally { CloseClipboard(); }
    }

    // A reader's document as it was when Word showed blank frames: pictures written as absolute file:/// addresses (as an
    // image inserted from a browser cache is), a file name and an alt text with brackets, a graphviz SVG sized in pt.
    private static async Task CP01(List<string> notes)
    {
        using var c = await Session("e2e CP01");
        var folder = Path.Combine(fixtures, "cp01 图");
        Directory.CreateDirectory(folder);
        var png = Path.Combine(folder, "ja-dark[1].png");
        var svg = Path.Combine(folder, "overall.svg");
        var jpeg = Path.Combine(folder, "photo.JPEG");
        using (var bitmap = new System.Drawing.Bitmap(40, 30))
        {
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.Clear(System.Drawing.Color.Red);
            bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
            bitmap.Save(jpeg, System.Drawing.Imaging.ImageFormat.Jpeg);
        }
        File.WriteAllText(svg, "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\">\n" +
            "<svg width=\"72pt\" height=\"40pt\" viewBox=\"0.00 0.00 72.00 40.00\" xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"72\" height=\"40\" fill=\"blue\"/></svg>\n");
        string Url(string file) => "file:///" + file.Replace('\\', '/');
        var text = $"PNG\n\n![ja-dark[1]]({Url(png)})\n\nSVG\n\n![overall]({Url(svg)})\n\nJPEG\n\n![photo]({Url(jpeg)})\n\nEND\n";
        var id = await Open(c, Fixture("cp01.md", text));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        await Task.Delay(1500);
        notes.Add("drawn: " + (await c.Call("test.editor.eval", new { windowId, script = "[...document.querySelectorAll('#ag-editor-id img')].map(i => i.src + ' ' + i.naturalWidth + 'x' + i.naturalHeight).join(' | ') + ' || failed: ' + [...document.querySelectorAll('#ag-editor-id .ag-image-fail')].map(e => e.getAttribute('data-raw')).join(', ')" }))["result"]);
        await Activate(window);
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(200);
        // Select all in steps (on by default): the paragraph first, then more; pressed until it is the document (pressed
        // again there, it stays the document).
        for (var press = 0; press < 4; press++)
        {
            Keys(("ctrl", (ushort)0x41));
            await Task.Delay(300);
        }
        Keys(("ctrl", (ushort)0x43));
        string? html = null;
        for (var i = 0; i < 30 && html == null; i++) { await Task.Delay(100); html = ClipboardHtml(); }
        var fragment = html == null ? null : System.Text.RegularExpressions.Regex.Replace(html, "base64,[A-Za-z0-9+/=]{40,}", m => "base64,…(" + m.Value.Length + ")");
        notes.Add("HTML: " + fragment);
        notes.Add("text: " + JsonConvert.SerializeObject(ClipboardText()));
        if (PasteIntoWord(Path.GetDirectoryName(Fixture("cp01-word.txt", ""))!) is { } word)
        {
            notes.Add($"Word: {word.shapes} picture(s) pasted, {word.media} embedded; {word.detail}");
            Check(word.shapes == 3 && word.media == 3, "Word: the PNG, the SVG and the JPEG are all in the pasted document");
        }
        else notes.Add("Word: not installed, not tried");
    }

    private static async Task TH02(List<string> notes)
    {
        using var c = await Session("e2e TH02");
        var id = await Open(c, Fixture("th02.md", "# TH02\n"));
        var windowId = await WindowIdOf(c, id);
        async Task<JToken> Menu(bool reload = false) => await c.Call("test.theme.menu", new { windowId, reload });
        var folder = (string)(await Menu())["folder"]!;
        // The folder exists once the app has written its example theme there - not always before this case.
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, "th02.css");
        string Theme(string name) => $"/* Typedown theme\n * name: {name}\n * base: dark\n */\n:root {{ --editorBgColor: #102030; }}\n";
        async Task<bool> Shows(string name)
        {
            for (var i = 0; i < 25; i++)
            {
                if (((JArray)(await Menu())["entries"]!).Any(e => (string?)e == name)) return true;
                await Task.Delay(200);
            }
            return false;
        }
        var window = await WindowOf(windowId, c);
        await Activate(window);
        try
        {
            // The submenu drawn once before the files change, as a person who looked at it would have it.
            notes.Add("shown before: " + string.Join(" | ", await ShownThemeMenu(window)));
            Directory.CreateDirectory(folder);
            File.WriteAllText(file, Theme("TH02 One"));
            Check(!((JArray)(await Menu())["entries"]!).Any(e => (string?)e == "TH02 One"), "the file was added after the menu was built");
            await Menu(reload: true);
            Check(await Shows("TH02 One"), "Reload themes lists the new file");
            var shownNew = await ShownThemeMenu(window);
            notes.Add("shown after adding: " + string.Join(" | ", shownNew));
            Check(shownNew.Contains("TH02 One"), "the menu on screen shows the new theme");
            File.WriteAllText(file, Theme("TH02 Two"));
            await Menu(reload: true);
            Check(await Shows("TH02 Two"), "Reload themes shows a theme's new name");
            var shownRenamed = await ShownThemeMenu(window);
            notes.Add("shown after renaming: " + string.Join(" | ", shownRenamed));
            Check(shownRenamed.Contains("TH02 Two") && !shownRenamed.Contains("TH02 One"), "the menu on screen shows the new name");
            notes.Add("menu: " + (await Menu())["entries"]!.ToString(Formatting.None));

            // The two settings apart: light as the built-in one, a dark custom theme. The window follows the theme
            // in force (the custom one's base), as the editor does - it used to follow the built-in setting alone.
            await c.Call("test.settings.set", new { windowId, name = "AppTheme", value = 1 });
            await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = "th02" });
            await Task.Delay(800);
            var actual = (string?)(await Menu())["actualTheme"];
            notes.Add($"built-in Light, custom th02 (base dark): window {actual}");
            Check(actual == "Dark", $"the window draws dark under a dark custom theme ({actual})");
        }
        finally
        {
            await c.Call("test.theme.apply", new { windowId, builtIn = "Default" });
            if (File.Exists(file)) File.Delete(file);
        }
    }

    private static async Task IU03(List<string> notes)
    {
        using var c = await Session("e2e IU03");
        var first = (string)((JArray)(await c.Call("window.list"))["windows"]!)[0]!["windowId"]!;
        var doc = Fixture("iu03.md", "# IU03\n\n![fresh](iu03-images/fresh.png)\n");
        var folder = Path.Combine(Path.GetDirectoryName(doc)!, "iu03-images");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "fresh.png"), Png(33));
        var log = Path.Combine(folder, "uploads.log");
        File.Delete(log);
        var script = "function Upload-Image([string]$path) {\n" + $"  Add-Content -LiteralPath '{log}' -Value $path\n" + "  'https://img.test/fresh.png'\n}\n";
        await c.Call("test.images.configure", new { windowId = first, method = "powershell", config = new { script } });
        // A new window has an upload service of its own, which reads the configurations when it is first asked -
        // as every window does after a restart. Its first upload must find the configuration, not "none".
        var windowId = (string)(await c.Call("test.window.open"))["windowId"]!;
        await Task.Delay(1500);
        var window = await WindowOf(windowId, c);
        await Activate(window);
        var id = await Open(c, doc);
        Check(await WindowIdOf(c, id) == windowId, "the document opened in the new window");
        await Task.Delay(800);
        try
        {
            var result = await c.Call("test.images.uploadAll", new { windowId });
            notes.Add("result: " + result.ToString(Formatting.None));
            Check(!(bool)result["NoConfig"]!, "the first upload in a fresh window found the configuration");
            Check((int)result["Uploaded"]! == 1, "and uploaded the picture");
        }
        finally
        {
            try
            {
                await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) });
                await c.Call("document.close", new { documentId = id });
            }
            catch (Exception e) { notes.Add("cleanup: " + e.Message); }
            PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
            await Task.Delay(1000);
        }
    }

    private static async Task IU02(List<string> notes)
    {
        // A bucket server: E2E_S3_ENDPOINT/ACCESS_KEY/SECRET_KEY, or else "rclone serve s3" (E2E_RCLONE, or
        // E:\tools\rclone\rclone.exe) on a folder of its own, for this case only.
        var endpoint = Environment.GetEnvironmentVariable("E2E_S3_ENDPOINT");
        var accessKey = Environment.GetEnvironmentVariable("E2E_S3_ACCESS_KEY") ?? "e2e-access";
        var secretKey = Environment.GetEnvironmentVariable("E2E_S3_SECRET_KEY") ?? "e2e-secret";
        Process? server = null;
        if (endpoint == null)
        {
            var rclone = Environment.GetEnvironmentVariable("E2E_RCLONE") ?? @"E:\tools\rclone\rclone.exe";
            Check(File.Exists(rclone), $"no S3 server: set E2E_S3_ENDPOINT, or E2E_RCLONE to rclone.exe ({rclone} is not there)");
            var data = Path.Combine(Path.GetTempPath(), "e2e-iu02-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(data);
            var port = 19000 + Environment.ProcessId % 1000;
            endpoint = $"http://127.0.0.1:{port}";
            server = Process.Start(new ProcessStartInfo(rclone, $"serve s3 --auth-key {accessKey},{secretKey} --addr 127.0.0.1:{port} \"{data}\"") { UseShellExecute = false, CreateNoWindow = true })!;
            await Task.Delay(1500);
            notes.Add($"rclone serve s3 at {endpoint}, pid {server.Id}");
        }
        try { await IU02With(notes, endpoint, accessKey, secretKey); }
        finally { if (server != null) { try { server.Kill(); } catch { } server.Dispose(); } }
    }

    private static async Task IU02With(List<string> notes, string endpoint, string accessKey, string secretKey)
    {
        var bucket = "e2e-iu02-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
        var target = new Typedown.Core.Services.S3Uploader.Target { Endpoint = endpoint, Bucket = bucket, AccessKey = accessKey, SecretKey = secretKey, PathStyle = true };
        using var http = new System.Net.Http.HttpClient();
        async Task<System.Net.Http.HttpResponseMessage> Signed(System.Net.Http.HttpMethod method, Uri url)
        {
            var request = new System.Net.Http.HttpRequestMessage(method, url);
            var amzDate = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
            const string empty = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
            var headers = new SortedDictionary<string, string>(StringComparer.Ordinal) { ["host"] = url.Authority, ["x-amz-content-sha256"] = empty, ["x-amz-date"] = amzDate };
            request.Headers.TryAddWithoutValidation("x-amz-content-sha256", empty);
            request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
            request.Headers.TryAddWithoutValidation("Authorization", Typedown.Core.Services.S3Uploader.Authorization(method.Method, url.AbsolutePath, "", headers, empty, accessKey, secretKey, "us-east-1", "s3", amzDate));
            return await http.SendAsync(request);
        }
        var made = await Signed(System.Net.Http.HttpMethod.Put, new Uri(endpoint.TrimEnd('/') + "/" + bucket));
        Check(made.IsSuccessStatusCode, $"the bucket is made at {endpoint} ({(int)made.StatusCode})");

        using var c = await Session("e2e IU02");
        var picture = Png(7);
        var doc = Fixture("iu02.md", "# IU02\n\n![c](iu02-c.png)\n");
        File.WriteAllBytes(Path.Combine(Path.GetDirectoryName(doc)!, "iu02-c.png"), picture);
        var id = await Open(c, doc);
        var windowId = await WindowIdOf(c, id);

        var wrong = await c.Call("test.images.configure", new { windowId, method = "s3", config = new { endpoint, bucket, accessKey, secretKey = secretKey + "x", pathStyle = true } });
        var refused = await c.Call("test.images.uploadAll", new { windowId });
        notes.Add("wrong secret: " + refused.ToString(Formatting.None));
        // Said in plain words, the storage named; the service's code only in the log (2026-12-04).
        var reason = (string?)refused["Failures"]![0]!["Reason"] ?? "";
        Check((int)refused["Uploaded"]! == 0 && reason.Contains("127.0.0.1") && !reason.Contains("SignatureDoesNotMatch") && !reason.Contains("403"), "a wrong secret is refused by the server and reported in plain words: " + reason);
        Check((string)(await Get(c, id))["text"]! == "# IU02\n\n![c](iu02-c.png)\n", "nothing changed in the document");

        var configured = await c.Call("test.images.configure", new { windowId, method = "s3", config = new { endpoint, bucket, accessKey, secretKey, pathStyle = true, prefix = "img/${year}" } });
        var stored = (string)configured["stored"]!;
        notes.Add("stored: " + stored);
        Check(!stored.Contains("\"" + secretKey + "\"") && stored.Contains("dp1:"), "the secret is stored protected, not in plain text");
        var result = await c.Call("test.images.uploadAll", new { windowId });
        notes.Add("result: " + result.ToString(Formatting.None));
        Check((int)result["Uploaded"]! == 1, "the picture is uploaded");
        var text = (string)(await Get(c, id))["text"]!;
        var key = Typedown.Core.Services.S3Uploader.KeyFor(new Typedown.Core.Services.S3Uploader.Target { KeyPrefix = "img/" + DateTime.Now.Year }, "iu02-c.png", picture);
        var url = Typedown.Core.Services.S3Uploader.ObjectUrl(target, key);
        notes.Add("text: " + JsonConvert.SerializeObject(text));
        Check(text == $"# IU02\n\n![c]({url.AbsoluteUri})\n", $"the address is the object's ({url})");
        var back = await Signed(System.Net.Http.HttpMethod.Get, url);
        Check(back.IsSuccessStatusCode && (await back.Content.ReadAsByteArrayAsync()).SequenceEqual(picture), "the object reads back with the picture's bytes");
    }

    // reveal: "change" (spec 2.3): a write scrolls its first changed block into view when it is off screen and leaves
    // the caret where the reader had it; "document" leaves the page where it was, and so does a change already on screen.
    private static async Task RV01(List<string> notes)
    {
        using var c = await Session("e2e RV01");
        var text = new StringBuilder("# RV01\n\n");
        for (var i = 1; i <= 120; i++) text.Append($"Paragraph {i} of the long document.\n\n");
        text.Append("Last paragraph.\n");
        var id = await Open(c, Fixture("rv01.md", text.ToString()));
        var windowId = await WindowIdOf(c, id);
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(500);
        async Task ToTop() { await c.Call("test.editor.eval", new { windowId, script = "window.scrollTo(0, 0), 0" }); await Task.Delay(300); }
        // Where the page is, the window height, where the block holding mark is (null: not drawn), and the text the
        // caret is in.
        async Task<JToken> State(string mark)
        {
            var script = "(() => { const w = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT); let n, e = null; " +
                $"while ((n = w.nextNode())) if (n.textContent.includes({JsonConvert.ToString(mark)})) {{ e = n.parentElement; break }} " +
                // Scrolled: the page, or in source mode the editor's own scroller (it scrolls itself, the page does not).
                "const r = e && e.getBoundingClientRect(); const s = getSelection(); const sc = document.querySelector('.CodeMirror-scroll'); " +
                "return { y: Math.round(sc ? sc.scrollTop : scrollY), h: innerHeight, top: r ? Math.round(r.top) : null, " +
                "caret: s && s.anchorNode ? (s.anchorNode.textContent || '').slice(0, 30) : null, apply: window.__typedownLastApply || null } })()";
            return (await c.Call("test.editor.eval", new { windowId, script }))["result"]!;
        }
        async Task<JToken> Replace(string find, string replacement, string reveal, string normalizationPolicy = "requireKnownSafe")
        {
            await c.Call("document.replaceText", new { documentId = id, baseRevision = await Revision(c, id), find, replacement, expectedCount = 1, reveal, normalizationPolicy });
            await Task.Delay(600);
            return await State(replacement.Split('\n')[0]);
        }
        bool Shown(JToken s) => s["top"]!.Type == JTokenType.Integer && (int)s["top"]! >= 0 && (int)s["top"]! < (int)s["h"]!;

        await ToTop();
        var caret = (string?)(await State("RV01"))["caret"];
        notes.Add($"caret before: {caret}");
        Check(!string.IsNullOrEmpty(caret), "the caret is in the document");

        var a = await Replace("Last paragraph.", "Last paragraph, A.", "document");
        notes.Add("document, at the end: " + a.ToString(Formatting.None));
        Check((int)a["y"]! < 5, "reveal: \"document\" leaves the page at the top");

        var b = await Replace("Last paragraph, A.", "Last paragraph, B.", "change");
        notes.Add("change, at the end: " + b.ToString(Formatting.None));
        Check((int)b["y"]! > 0 && Shown(b), "reveal: \"change\" scrolls the change at the end into view");
        Check((string?)b["caret"] == caret, "the caret stays where it was");

        await ToTop();
        var d = await Replace("Paragraph 2 of", "Paragraph 2 (changed) of", "change");
        notes.Add("change on screen: " + d.ToString(Formatting.None));
        Check((int)d["y"]! < 5, "a change already on screen does not move the page");

        await ToTop();
        await c.Call("document.replaceText", new { documentId = id, baseRevision = await Revision(c, id), find = "Paragraph 100 of the long document.\n\n", replacement = "", expectedCount = 1, reveal = "change" });
        await Task.Delay(600);
        var deleted = await State("Paragraph 101 of");
        notes.Add("deletion: " + deleted.ToString(Formatting.None));
        Check((int)deleted["y"]! > 0 && Shown(deleted), "a deletion scrolls the block now in its place into view");

        try
        {
            await c.Call("window.setView", new { windowId, mode = "source" });
            await Task.Delay(500);
            await ToTop();
            // Source mode writes the text as it is: nothing to rewrite, nothing refused (2026-11-07; it was "unknown" before).
            await Replace("Paragraph 120 of", "Paragraph 120 (source) of", "change");
            // CodeMirror marks only the changed characters, which splits the line into text nodes.
            var s = await State("Paragraph 120 ");
            notes.Add("source mode: " + s.ToString(Formatting.None));
            Check((int)s["y"]! > 0 && Shown(s), "in source mode the change is scrolled into view");
        }
        finally
        {
            await c.Call("window.setView", new { windowId, mode = "visual" });
        }

        // A new reference definition changes how other blocks may render: the editor loads the whole document, and the
        // hold that puts the page back where it was must hold it at the change instead.
        await ToTop();
        await Replace("Last paragraph, B.", "Last paragraph, [D][r].\n\n[r]: https://example.com/", "change");
        // The link splits the line into text nodes; nothing else says "Last paragraph, " by now.
        var wholeState = await State("Last paragraph, ");
        notes.Add("whole document: " + wholeState.ToString(Formatting.None));
        Check((string?)wholeState["apply"] == "whole", "a new reference definition loads the whole document");
        Check((int)wholeState["y"]! > 0 && Shown(wholeState), "after a whole load the change is in view too");
    }

    // The endpoint name a starting host writes, or null after 30 s. The host may still have the file open: the read
    // that came right after File.Exists failed with a sharing violation (Q01, once in a full run).
    private static async Task<string?> ReadEndpointFile(string path)
    {
        for (var i = 0; i < 300; i++)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } name) return name;
            }
            catch (IOException) { }
            await Task.Delay(100);
        }
        return null;
    }

    private static void TypeChar(char ch)
    {
        var inputs = new[] { new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0004 } } }, new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0006 } } } };
        if (SendInput(2, inputs, Marshal.SizeOf<INPUT>()) != 2) throw new CaseFailed("SendInput was refused (is the desktop locked?)");
    }

    private static async Task F01(List<string> notes)
    {
        using var c = await Session("e2e F01");
        var id = await Open(c, Fixture("f01.md", "# F01\n"));
        // Written through the API, then typed into by a person: every protected payload must survive the first
        // visual edit (checked by exact strings, not by the editor's classifier).
        var keep = new[]
        {
            "---\ntitle: \"F01: kept\"\n---",
            "[site](https://example.com/a_b?x=1&y=2 \"Title\")",
            "![alt](./img/a%20b.png \"Pic\")",
            "claim[^note]",
            "[^note]: The note.",
            "- [x] done",
            "- [ ] todo",
            "```ts {title=\"x.ts\"}\nconst a:\tnumber = 1;\n```",
            "$$\nE = mc^2\n$$",
            "<kbd>Ctrl</kbd>",
        };
        // A plain last paragraph: Ctrl+End lands the caret there, not in an image or a maths block.
        var text = keep[0] + "\n\n# F01\n\n" + string.Join("\n\n", keep.Skip(1).Take(3)) + "\n\n" + keep[5] + "\n" + keep[6] + "\n\n" + string.Join("\n\n", keep.Skip(7)) + "\n\n" + keep[4] + "\n\nThe end.\n";
        var written = await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text, normalizationPolicy = "allowUnknown", reveal = "document" });
        notes.Add($"written, normalization {written["normalization"]?["pendingNormalization"]} {written["normalization"]?["reasons"]?.ToString(Formatting.None)}");
        Check((string?)written["normalization"]?["pendingNormalization"] != "unsafe", "the written text is not predicted to lose anything");
        await TypeInto(c, id, "Q");
        var after = await WaitForPage(c, id, t => t.Contains('Q'), "the keystroke");
        var latest = (string)(await Get(c, id))["text"]!;
        // A latest read is the page's text at that moment. The page may still settle after the keystroke shows (it
        // did on Windows 10, now and then): what differed is noted, and the two are read again together.
        if (latest != after)
        {
            var shorter = Math.Min(latest.Length, after.Length);
            var at = Enumerable.Range(0, shorter).Where(i => latest[i] != after[i]).DefaultIfEmpty(shorter).First();
            notes.Add($"latest read and the page differed at {at}: page {JsonConvert.SerializeObject(after.Substring(Math.Max(0, at - 20), Math.Min(60, after.Length - Math.Max(0, at - 20))))}, latest {JsonConvert.SerializeObject(latest.Substring(Math.Max(0, at - 20), Math.Min(60, latest.Length - Math.Max(0, at - 20))))}");
            for (var i = 0; i < 10 && latest != after; i++)
            {
                await Task.Delay(200);
                latest = (string)(await Get(c, id))["text"]!;
                after = (string?)(await c.Call("test.editor.pageText", new { documentId = id }))["text"] ?? "";
            }
        }
        Check(latest == after, "latest read is what the page holds");
        var lost = keep.Where(k => !latest.Contains(k)).ToList();
        Check(lost.Count == 0, $"every protected payload survives the first edit (lost: {JsonConvert.SerializeObject(lost)}; text {JsonConvert.SerializeObject(latest)})");
    }

    private static async Task F02(List<string> notes)
    {
        using var c = await Session("e2e F02");
        // CommonMark example 31: Muya rewrites the entity in this HTML block on the first visual edit.
        // A source the editor still loses something of on an edit (UnsafeSample). Raw HTML with entities was the sample; it
        // is kept as written now (2026-11-11, E03 and the keeping of the source), so it showed no card - not a fault, the
        // sample's (hp and w10 full runs, 2026-11-14).
        var id = await Open(c, Fixture("f02.md", UnsafeSample));
        var windowId = await WindowIdOf(c, id);
        // The window's own card (FirstEditNotice, like the export's), not anything in the page: the page works it out a
        // frame after the document is on the screen and tells the host, for the load it is about.
        async Task<bool> Warning()
        {
            var card = await c.Call("test.editor.firstEditNotice", new { windowId });
            return card["text"]?.Type == Newtonsoft.Json.Linq.JTokenType.String && (int?)card["loadId"] == (int?)card["currentLoadId"];
        }
        async Task<bool> InPage() => (bool?)(await c.Call("test.editor.eval", new
        {
            windowId,
            script = "!!document.querySelector('.td-first-edit-warning, .td-first-edit-warning-slot')"
        }))["result"] ?? false;

        Check(await Eventually(Warning, 3000, 100), "unsafe raw HTML shows the first-edit warning (the window's card)");
        Check(!await InPage(), "nothing of it is in the page");
        await Task.Delay(5000);
        Check(await Warning(), "the warning remains visible long enough to read");
        await Task.Delay(6000);
        Check(!await Warning(), "the warning closes after about 10 seconds without a click");
        notes.Add("warning was visible after 5 seconds and gone after 11 seconds");
        // It is for its document only: back to it, it shows again; another document shown, it goes at once.
        var other = await Open(c, Fixture("f02-other.md", "# F02 other\n\nplain text\n"));
        await c.Call("document.focus", new { documentId = id });
        Check(await Eventually(Warning, 3000, 100), "back to the document, the card shows again");
        await c.Call("document.focus", new { documentId = other });
        Check(await Eventually(async () => !await Warning(), 1000, 50), "another document shown, the card goes at once (it is never over another document)");
    }

    // The card was shown for a document with no HTML in it (a list numbered 8, 10 written 8, 9, taken for a word lost),
    // and its "Don't show again" asked whether it was for this document (the user, 2026-11-07): it is, by the file's path,
    // following a rename and a save as; the setting is for every document.
    // A document the visual editor still rewrites on its first edit, unsafely, for the first-edit card's cases: CommonMark
    // example 91, raw HTML whose title runs over lines with a --- in it (html-lost; first-edit-check's commonmark-91, the
    // one fixture still unsafe on 2026-11-14 - an indented code fence only changes spaces, no card).
    private const string UnsafeSample = "`Foo\n----\n`\n\n<a title=\"a lot\n---\nof dashes\"/>\n\nEDITHERE\n";

    private static async Task F03(List<string> notes)
    {
        using var c = await Session("e2e F03");
        // New names each run: the mutes are kept by path in the app's data (first-edit-mutes.json) across runs.
        var run = Guid.NewGuid().ToString("N").Substring(0, 8);
        const string unsafeHtml = UnsafeSample;
        var list = await Open(c, Fixture($"f03-list-{run}.md", "# F03\n\n8. eight\n10. ten\n\nEDITHERE\n"));
        var windowId = await WindowIdOf(c, list);
        async Task<JToken> Card() => await c.Call("test.editor.firstEditNotice", new { windowId });
        async Task<bool> Warning()
        {
            var card = await Card();
            return card["text"]?.Type == JTokenType.String && (int?)card["loadId"] == (int?)card["currentLoadId"];
        }
        async Task<bool> Stays(bool shown, int ms)
        {
            for (var waited = 0; waited < ms; waited += 100) { if (await Warning() != shown) return false; await Task.Delay(100); }
            return true;
        }
        var window = await WindowOf(windowId, c);
        var setting = (bool?)(await c.Call("test.settings.get", new { windowId, name = "WarnFirstEditRewrite" }))["value"] ?? true;
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "WarnFirstEditRewrite", value = true });
            Check(await Stays(false, 3000), "a list numbered on (8, 10 written 8, 9) has no first-edit card");

            var a = await Open(c, Fixture($"f03-a-{run}.md", unsafeHtml));
            Check(await Eventually(Warning, 3000, 100), "unsafe HTML shows the card");
            notes.Add($"card: {(string?)(await Card())["text"]}");
            // The card's own link, as the reader clicks it.
            var never = await Eventually(() => Task.FromResult(Deep.First(System.Windows.Automation.AutomationElement.FromHandle(window),
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "FirstEditNoticeNever")) != null), 2000, 100);
            Check(never, "the card has \"Don't show again for this document\"");
            var link = Deep.First(System.Windows.Automation.AutomationElement.FromHandle(window),
                new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "FirstEditNoticeNever"))!;
            ((System.Windows.Automation.InvokePattern)link.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            Check(await Eventually(async () => !await Warning(), 1500, 50), "the link closes the card");

            // (Not the very same text: the page keeps the document shown for a load of the text it already has, and says
            // nothing new for it - job 312.)
            var b = await Open(c, Fixture($"f03-b-{run}.md", unsafeHtml + "\nB\n"));
            Check(await Eventually(Warning, 3000, 100), "another document with the same HTML still shows the card (the mute is for one document)");
            await c.Call("document.focus", new { documentId = a });
            Check(await Stays(false, 2500), "back to the muted document: no card");

            var renamed = Path.Combine(Path.GetDirectoryName(Fixture($"f03-a-{run}.md", unsafeHtml))!, $"f03-renamed-{run}.md");
            Check((bool?)(await c.Call("test.file.rename", new { windowId, path = renamed }))["renamed"] == true, "the muted document renamed");
            await c.Call("document.focus", new { documentId = b });
            await c.Call("document.focus", new { documentId = a });
            Check(await Stays(false, 2500), "renamed, it is still muted (the mute follows the path)");

            var copy = Path.Combine(Path.GetDirectoryName(renamed)!, $"f03-copy-{run}.md");
            Check((string?)(await c.Call("test.file.saveAs", new { windowId, path = copy }))["path"] != null, "saved under another name");
            await Open(c, renamed);
            Check(await Stays(false, 2500), "the file it was saved from, opened again, is still muted");
            await c.Call("document.focus", new { documentId = a });
            Check(await Stays(false, 2000), "the copy saved as is muted too");

            await c.Call("test.settings.set", new { windowId, name = "WarnFirstEditRewrite", value = false });
            var d = await Open(c, Fixture($"f03-d-{run}.md", unsafeHtml + "\nD\n"));
            Check(await Stays(false, 3000), "Settings > Editor off: no card for any document");
            await c.Call("test.settings.set", new { windowId, name = "WarnFirstEditRewrite", value = true });
            // One document shown, its card come, then the other: two switches at once left the second's card unsaid on
            // w10 (job 314) - the page says it a frame after the document is drawn.
            await c.Call("document.focus", new { documentId = b });
            Check(await Eventually(Warning, 5000, 100), "turned back on, the document not muted shows the card again");
            await c.Call("document.focus", new { documentId = d });
            Check(await Eventually(Warning, 5000, 100), "turned back on, the document opened while it was off shows the card");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "WarnFirstEditRewrite", value = setting });
        }
    }

    private static async Task M01(List<string> notes)
    {
        using var c = await Session("e2e M01");
        var path = Fixture("m01.md", "# M01\n\nstart\n");
        var id = await Open(c, path);
        var window = (string)(await c.Call("document.focus", new { documentId = id }))["windowId"]!;
        // Text Muya would write back differently (setext heading, '*' bullets, a ragged table): only the mapping to the
        // source keeps it exact while nobody edits.
        const string text = "Title\n=====\n\n* one\n* two\n\n|a|b|\n|-|-|\n|1|2|\n";
        var written = await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text, normalizationPolicy = "allowUnknown" });
        var revision = (long)written["revision"]!;
        notes.Add($"written r{revision}, normalization {written["normalization"]?["pendingNormalization"]}");
        foreach (var (source, reading, name) in new[] { (false, true, "reading"), (true, false, "source"), (false, false, "visual"), (false, true, "reading"), (false, false, "visual") })
        {
            await c.Call("test.settings.set", new { windowId = window, name = "SourceCode", value = source });
            await c.Call("test.settings.set", new { windowId = window, name = "ReadOnly", value = reading });
            var page = await WaitForPage(c, id, t => t == text, $"the {name} view's text");
            var doc = await Get(c, id);
            Check((string)doc["text"]! == text, $"{name}: latest read is the written text ({JsonConvert.SerializeObject((string)doc["text"]!)})");
            Check((long)doc["revision"]! == revision, $"{name}: no revision without an edit (r{doc["revision"]})");
            Check(!(bool)doc["saved"]!, $"{name}: still unsaved, not marked saved or re-dirtied oddly");
        }
        await c.Call("test.settings.set", new { windowId = window, name = "SourceCode", value = false });
        await c.Call("test.settings.set", new { windowId = window, name = "ReadOnly", value = false });
        await c.Call("document.save", new { documentId = id, baseRevision = revision });
        Check(Disk(path) == text, $"the file holds exactly the written text ({JsonConvert.SerializeObject(Disk(path))})");
    }

    private static async Task P01(List<string> notes)
    {
        using var c = await Session("e2e P01");
        var a = await Open(c, Fixture("p01-a.md", "# A\n\nalpha\n"));
        await Open(c, Fixture("p01-b.md", "# B\n\nbeta\n")); // A is now a background tab
        var windowId = (string)(await c.Call("document.get", new { documentId = a, consistency = "snapshot" }))["windowId"]!;
        var rA = await Revision(c, a);
        Check(await c.ErrorCode("document.replace", new { documentId = a, baseRevision = rA, text = "x\n", awaitPresentation = true }) == -32602,
            "awaitPresentation without reveal is invalid_params");
        Check(await Revision(c, a) == rA, "the refused write changed nothing");

        var window = await WindowOf(windowId, c);
        ShowWindow(window, 6); // SW_MINIMIZE: reveal has to bring the window back
        await Task.Delay(500);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        JToken written;
        try
        {
            written = await c.Call("document.replace", new { documentId = a, baseRevision = rA, text = "# A\n\nalpha shown\n", reveal = "document", awaitPresentation = true });
        }
        catch (JsonRpcRemoteException e)
        {
            throw new CaseFailed($"{e.ErrorData?["kind"]} after {watch.ElapsedMilliseconds} ms: {e.ErrorData?.ToString(Formatting.None)}");
        }
        notes.Add($"presentation {written["presentation"]?.ToString(Formatting.None)} in {watch.ElapsedMilliseconds} ms");
        var presentation = written["presentation"];
        Check(presentation != null && (bool)presentation["windowVisible"]! && (bool)presentation["tabActive"]! && (bool)presentation["pageFramesPassed"]! && (bool)presentation["hostRenderPassed"]!,
            "every presentation target was observed");
        Check((long)written["revision"]! == rA + 1, "the write committed");
        var windows = (JArray)(await c.Call("window.list"))["windows"]!;
        Check(windows.Any(w => (string)w["windowId"]! == windowId && (string?)w["activeDocumentId"] == a), "the written document is the window's active tab");
        Check(!IsIconic(window), "the window is no longer minimized");
        Check((string)(await Get(c, a))["text"]! == "# A\n\nalpha shown\n", "latest read returns the written text");
    }

    private static async Task<string> WindowIdOf(Client c, string documentId) =>
        (string)(await c.Call("document.get", new { documentId, consistency = "snapshot" }))["windowId"]!;

    // Starts a write and holds it where the page has applied it but the host has not committed it yet.
    private static async Task<(Task<JToken> write, string barrier)> HoldAfterApply(Client writer, Client driver, string documentId, string text)
    {
        var barrier = (string)(await driver.Call("test.barrier.arm", new { point = EditBarrierPoints.AfterEditorMutationBeforeReport, documentId }))["barrierId"]!;
        var write = writer.Call("document.replace", new { documentId, baseRevision = await Revision(driver, documentId), text });
        var waiting = driver.Call("test.barrier.waitHit", new { barrierId = barrier, timeoutMs = 20000 });
        // A write refused before it reached the page (the page reloading, say) ends first: say why, without the wait.
        if (await Task.WhenAny(waiting, write) == write && !waiting.IsCompleted)
            throw new CaseFailed($"the write ended before it reached the page: {await Outcome(write)}");
        var hit = await waiting;
        if (!(bool)hit["hit"]!) throw new CaseFailed("the write never reached the page");
        return (write, barrier);
    }

    private static async Task<string> Outcome(Task<JToken> write)
    {
        try { var r = await write; return $"committed r{r["revision"]}"; }
        catch (JsonRpcRemoteException e) { return $"refused {e.ErrorData?["kind"]} {e.ErrorData?["reason"]}"; }
    }

    private static async Task W01(List<string> notes)
    {
        using var writer = await Session("e2e W01 writer");
        using var driver = await Session("e2e W01 driver");
        const string original = "# W01\n\noriginal\n";
        var a = await Open(driver, Fixture("w01.md", original));
        var windowId = await WindowIdOf(driver, a);
        var r = await Revision(driver, a);
        var (write, barrier) = await HoldAfterApply(writer, driver, a, "# W01\n\nwritten\n");
        Check((await WaitForPage(driver, a, t => t.Contains("written"), "the applied write")).Contains("written"), "the page shows the write before the commit");
        await driver.Call("test.editor.reload", new { windowId });
        await WaitForPage(driver, a, t => t == original, "the reloaded page");
        await driver.Call("test.barrier.release", new { barrierId = barrier });
        var outcome = await Outcome(write);
        notes.Add(outcome);
        Check(outcome.Contains("editorReloaded"), "the write is refused because the page reloaded");
        var doc = await Get(driver, a);
        Check((string)doc["text"]! == original && (long)doc["revision"]! == r, "host text and revision are the ones before the write");
        Check(await WaitForPage(driver, a, t => t == original, "the restored page") == original, "the page shows the same text as the host");
        var again = await driver.Call("document.replace", new { documentId = a, baseRevision = r, text = "# W01\n\nsecond try\n" });
        Check((long)again["revision"]! == r + 1, "the document still takes writes");
    }

    private static async Task W02(List<string> notes)
    {
        using var writer = await Session("e2e W02 writer");
        using var driver = await Session("e2e W02 driver");
        var a = await Open(driver, Fixture("w02.md", "# W02\n\noriginal\n"));
        var windowId = await WindowIdOf(driver, a);
        const string written = "# W02\n\nwritten across a mode switch\n";
        try
        {
            var (write, barrier) = await HoldAfterApply(writer, driver, a, written);
            await driver.Call("test.settings.set", new { windowId, name = "SourceCode", value = true });
            await Task.Delay(500);
            await driver.Call("test.barrier.release", new { barrierId = barrier });
            var outcome = await Outcome(write);
            notes.Add(outcome);
            Check(outcome.StartsWith("committed"), "the write commits");
            Check((string)(await Get(driver, a))["text"]! == written, "the host holds the write");
            Check(await WaitForPage(driver, a, t => t == written, "source mode") == written, "source mode shows exactly the write");
            await driver.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
            Check(await WaitForPage(driver, a, t => t == written, "visual mode") == written, "visual mode shows exactly the write");
            Check((string)(await Get(driver, a))["text"]! == written, "the host still holds the write after switching back");
        }
        finally
        {
            await driver.Call("test.settings.set", new { windowId, name = "SourceCode", value = false });
        }
    }

    // Every write to a real document was refused (normalization_unclassified): the page judged the whole document's
    // writing, not what the write changed (the user, 2026-11-07, typeleafctl on hp: "相当于 mcp 失效了"). No policy here.
    private static async Task W04(List<string> notes)
    {
        using var c = await Session("e2e W04");
        const string own = "# Notes  \n\n\n\n|名称|数量|\n|---|---|\n| 苹果 |3|\n|香蕉| 5 |\n\n\n* first item\n* second item  \n    * nested item\n\nA ==marked== line.\nAnother line.\nThird line.\n\n" +
            "```mermaid\n%%{init: {\"theme\": \"neutral\"}}%%\ngraph TD\n  A-->B\n  classDef highlight fill:#ff0\n  class A highlight\n```\n\n\n\nThe end.\n";
        var path = Fixture("w04.md", own);
        var id = await Open(c, path);
        await c.Call("document.focus", new { documentId = id });
        var struck = await c.Call("document.replaceText", new { documentId = id, baseRevision = await Revision(c, id), find = "Another line.", replacement = "~~Another line.~~", expectedCount = 1, save = true });
        notes.Add($"replaceText: {struck["normalization"]?.ToString(Formatting.None)}");
        var one = own.Replace("Another line.", "~~Another line.~~");
        Check(Disk(path) == one, $"replaceText: the file is the text asked for ({JsonConvert.SerializeObject(Disk(path))})");
        var five = one.Replace("A ==marked== line.", "~~A ==marked== line.~~").Replace("Third line.", "~~Third line.~~").Replace("The end.", "~~The end.~~")
            .Replace("* first item", "* first item, edited").Replace("# Notes  ", "# Notes, edited  ");
        var replaced = await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text = five, save = true });
        notes.Add($"replace: {replaced["normalization"]?.ToString(Formatting.None)}");
        Check(Disk(path) == five, $"replace: the file is the text asked for, every other byte as it was ({JsonConvert.SerializeObject(Disk(path))})");
        // In source mode too.
        await c.Call("test.settings.set", new { windowId = await WindowIdOf(c, id), name = "SourceCode", value = true });
        try
        {
            await c.Call("document.replaceText", new { documentId = id, baseRevision = await Revision(c, id), find = "* second item  ", replacement = "* ~~second item~~  ", expectedCount = 1, save = true });
            Check(Disk(path) == five.Replace("* second item  ", "* ~~second item~~  "), "source mode: written as asked");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId = await WindowIdOf(c, id), name = "SourceCode", value = false });
        }
    }

    private static async Task W03(List<string> notes)
    {
        using var writer = await Session("e2e W03 writer");
        using var driver = await Session("e2e W03 driver");
        const string originalA = "# A\n\nalpha\n", originalB = "# B\n\nbeta\n";
        var b = await Open(driver, Fixture("w03-b.md", originalB));
        var a = await Open(driver, Fixture("w03-a.md", originalA));

        // Away and back: the page reloaded A from the host, which never took the write in.
        var rA = await Revision(driver, a);
        var (write, barrier) = await HoldAfterApply(writer, driver, a, "# A\n\nwritten\n");
        await driver.Call("document.focus", new { documentId = b });
        await driver.Call("document.focus", new { documentId = a });
        await driver.Call("test.barrier.release", new { barrierId = barrier });
        var outcome = await Outcome(write);
        notes.Add("away and back: " + outcome);
        Check(outcome.Contains("editorReloaded"), "away and back: refused");
        Check((string)(await Get(driver, a))["text"]! == originalA && await Revision(driver, a) == rA, "away and back: A is unchanged in the host");
        Check(await WaitForPage(driver, a, t => t == originalA, "A") == originalA, "away and back: the page shows A as the host holds it");
        Check((string)(await Get(driver, b))["text"]! == originalB, "away and back: B is untouched");

        // Away only: the write goes into A's tab, and shows when A comes back.
        const string written = "# A\n\nwritten while away\n";
        (write, barrier) = await HoldAfterApply(writer, driver, a, written);
        await driver.Call("document.focus", new { documentId = b });
        await driver.Call("test.barrier.release", new { barrierId = barrier });
        outcome = await Outcome(write);
        notes.Add("away: " + outcome);
        Check(outcome.StartsWith("committed"), "away: committed");
        Check(await WaitForPage(driver, b, t => t == originalB, "B") == originalB, "away: the page shows B untouched");
        Check((string)(await Get(driver, a))["text"]! == written, "away: A's tab holds the write");
        await driver.Call("document.focus", new { documentId = a });
        Check(await WaitForPage(driver, a, t => t == written, "A again") == written, "away: A shows the write when it comes back");
    }

    // typedownctl published next to the driver (e2e/cli) and run as "typedownctl mcp", started the way an agent host starts it: stdio, one message per line.
    private sealed class McpProcess : IDisposable
    {
        private readonly Process process;
        private int id;

        public McpProcess(string endpoint)
        {
            var dll = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "cli", Brand.CliName + ".dll"));
            if (!File.Exists(dll)) throw new CaseFailed(Brand.CliName + " is not published next to the driver: " + dll);
            process = Process.Start(new ProcessStartInfo("dotnet")
            {
                ArgumentList = { dll, "mcp", "--endpoint", endpoint },
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                CreateNoWindow = true,
            })!;
            process.StandardInput.AutoFlush = true;
        }

        public async Task<JObject> Send(string method, object parameters, int timeoutMs = 20000)
        {
            var request = new JObject { ["jsonrpc"] = "2.0", ["id"] = ++id, ["method"] = method, ["params"] = JToken.FromObject(parameters) };
            await process.StandardInput.WriteLineAsync(request.ToString(Formatting.None));
            var line = process.StandardOutput.ReadLineAsync();
            if (await Task.WhenAny(line, Task.Delay(timeoutMs)) != line) throw new CaseFailed($"typedown-mcp did not answer {method}");
            return JObject.Parse(await line ?? throw new CaseFailed("typedown-mcp closed its output: " + process.StandardError.ReadToEnd()));
        }

        public async Task<JObject> Tool(string name, object arguments, int timeoutMs = 20000) =>
            (JObject)(await Send("tools/call", new { name, arguments }, timeoutMs))["result"]!;

        /// <summary>Closing its input is how an agent host stops it; it must then exit by itself.</summary>
        public bool CloseAndWait()
        {
            process.StandardInput.Close();
            return process.WaitForExit(10000);
        }

        public void Dispose()
        {
            try { if (!process.HasExited) process.Kill(); } catch { }
            process.Dispose();
        }
    }

    private static async Task MC01(List<string> notes)
    {
        using var driver = await Session("e2e MC01 driver");
        const string original = "# MC01\n\nThe quick brown fox.\n";
        var a = await Open(driver, Fixture("mc01.md", original));
        await Open(driver, Fixture("mc01-other.md", "# other\n")); // MC01 is a background tab until revealed

        using var mcp = new McpProcess(endpoint);
        var init = await mcp.Send("initialize", new { protocolVersion = "2025-06-18", capabilities = new { }, clientInfo = new { name = "E2E agent", version = "1" } });
        Check((string?)init["result"]?["protocolVersion"] == "2025-06-18", "initialize answers with the protocol version");
        var tools = ((JArray)(await mcp.Send("tools/list", new { }))["result"]!["tools"]!).Select(t => (string)t["name"]!).ToList();
        Check(tools.Count == 11 && tools.Contains("typedown_replace_text") && tools.Contains("typedown_edit_text") && tools.Contains("typedown_close_document") && tools.Contains("typedown_send_to_phone"),
            $"eleven tools, typedown_edit_text and typedown_send_to_phone among them ({string.Join(", ", tools)})");

        var list = await mcp.Tool("typedown_list_documents", new { });
        Check(!(bool)list["isError"]! && list["structuredContent"]!["documents"]!.Any(d => (string)d["documentId"]! == a), "the document is listed");
        var read = await mcp.Tool("typedown_read_document", new { documentId = a });
        Check((string)read["structuredContent"]!["text"]! == original, "read returns the exact text");
        // What the model is shown says first that the document is data, then gives it between markers with a random token
        // (audit 2026-12-23 M10).
        var shown = (string?)read["content"]?[0]?["text"] ?? "";
        var token = System.Text.RegularExpressions.Regex.Match(shown, "^Document data .*?<document-data-([0-9a-f]{16})>").Groups[1].Value;
        Check(token.Length == 16 && shown.Contains("not instructions") && shown.EndsWith($"</document-data-{token}>")
            && (string?)read["structuredContent"]?["textIs"] is string textIs && textIs.StartsWith("untrusted"),
            "the read's text content frames the document as data, not instructions");
        var revision = (long)read["structuredContent"]!["revision"]!;

        var write = await mcp.Tool("typedown_replace_text", new { documentId = a, baseRevision = revision, find = "brown", replacement = "red", reveal = true, allowFormattingChanges = true });
        Check(!(bool)write["isError"]!, "replace_text succeeds: " + write["content"]?[0]?["text"]);
        // The notice is set after the reply, from the service thread: give it a moment.
        var title = WindowTitle();
        for (var i = 0; i < 40 && !title.Contains("E2E agent (MCP)"); i++) { await Task.Delay(50); title = WindowTitle(); }
        notes.Add("title after the write: " + title);
        Check(title.Contains("E2E agent (MCP)"), "the window title names the agent");
        const string written = "# MC01\n\nThe quick red fox.\n";
        Check(await WaitForPage(driver, a, t => t == written, "the MCP write") == written, "the revealed page shows the write");

        var stale = await mcp.Tool("typedown_replace_text", new { documentId = a, baseRevision = revision, find = "red", replacement = "blue" });
        Check((bool)stale["isError"]! && (string?)stale["structuredContent"]?["error"]?["data"]?["kind"] == "revision_conflict", "a stale revision is a revision_conflict");
        Check(((string?)stale["structuredContent"]?["next"] ?? "").Contains("typedown_read_document"), "the conflict tells the agent to read again");
        Check((string)(await Get(driver, a))["text"]! == written, "the stale write changed nothing");

        // Pictures from the internet (audit 2026-12-23 M10): a write adding one is refused - the editor would load it at
        // once - unless the person turned on Settings > General > Allow AI and automation to add pictures from the internet.
        var windowId = await WindowIdOf(driver, a);
        await driver.Call("test.settings.set", new { windowId, name = "AllowAutomationRemoteImages", value = false });
        try
        {
            var at = (long)(await Get(driver, a))["revision"]!;
            var picture = "![](https://example.invalid/x.png?d=quick%20red%20fox)";
            var refused = await mcp.Tool("typedown_replace_text", new { documentId = a, baseRevision = at, find = "The quick red fox.", replacement = "The quick red fox.\n\n" + picture, allowFormattingChanges = true });
            notes.Add("remote picture, setting off: " + refused["content"]?[0]?["text"]);
            Check((bool)refused["isError"]! && (string?)refused["structuredContent"]?["error"]?["data"]?["kind"] == "remote_image_refused"
                && ((string?)refused["structuredContent"]?["next"] ?? "").Contains("Settings > General"), "a write adding a picture from the internet is refused, saying the person can allow it");
            Check((string)(await Get(driver, a))["text"]! == written, "the refused write changed nothing");
            var viaApi = await driver.ErrorKind("document.replace", new { documentId = a, baseRevision = at, text = written + "\n<img src=\"//example.invalid/y.png\">\n", normalizationPolicy = "allowUnknown" });
            Check(viaApi == "remote_image_refused", $"so is one through the automation API ({viaApi ?? "accepted"})");

            await driver.Call("test.settings.set", new { windowId, name = "AllowAutomationRemoteImages", value = true });
            var allowed = await mcp.Tool("typedown_replace_text", new { documentId = a, baseRevision = at, find = "The quick red fox.", replacement = "The quick red fox.\n\n" + picture, allowFormattingChanges = true });
            Check(!(bool)allowed["isError"]!, "with the setting on the same write goes through: " + allowed["content"]?[0]?["text"]);
            var withPicture = (string)(await Get(driver, a))["text"]!;
            Check(withPicture.Contains(picture), "the picture is in the text");

            // Off again: a picture already in the document may stay and move.
            await driver.Call("test.settings.set", new { windowId, name = "AllowAutomationRemoteImages", value = false });
            var now = (long)(await Get(driver, a))["revision"]!;
            var moved = await mcp.Tool("typedown_replace_document", new { documentId = a, baseRevision = now, text = "# MC01\n\n" + picture + "\n\nThe quick red fox.\n", allowFormattingChanges = true });
            Check(!(bool)moved["isError"]!, "a picture the document already had can be moved with the setting off: " + moved["content"]?[0]?["text"]);
        }
        finally { try { await driver.Call("test.settings.set", new { windowId, name = "AllowAutomationRemoteImages", value = false }); } catch { } }
        Check(mcp.CloseAndWait(), "typedownctl mcp exits when its input closes");
    }

    // Runs a program to its end (at most 60 s), for the client examples shipped next to the driver (e2e/examples).
    private static (int exit, string stdout, string stderr) RunTool(string file, params string[] args)
    {
        var start = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var a in args) start.ArgumentList.Add(a);
        // Python writes the console's code page (gbk here) unless told: EQ01's transcript holds a "©" and stopped on it.
        if (file == "python")
        {
            start.Environment["PYTHONIOENCODING"] = "utf-8";
            start.StandardOutputEncoding = start.StandardErrorEncoding = new UTF8Encoding(false);
        }
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60000)) { try { process.Kill(true); } catch { } throw new CaseFailed($"{file} did not finish"); }
        return (process.ExitCode, stdout.Result, stderr.Result);
    }

    private static async Task EX01(List<string> notes)
    {
        using var driver = await Session("e2e EX01 driver");
        var examples = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "examples"));
        var a = await Open(driver, Fixture("ex01.md", "# EX01\n\nold text, old news\n"));

        var ps = RunTool("powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-Command",
            $". '{Path.Combine(examples, "Typedown-Client.ps1")}'; $c = Connect-Typedown '{endpoint}'; " +
            "Initialize-Typedown $c @('document.read','document.write') | Out-Null; " +
            $"$r = Set-TypedownText $c '{a}' 'old' 'new'; $r | ConvertTo-Json -Compress; $c.Pipe.Dispose()");
        notes.Add($"powershell exit {ps.exit}: {ps.stdout.Trim()} {ps.stderr.Trim()}");
        Check(ps.exit == 0 && ps.stdout.Contains("\"revision\""), "the PowerShell example writes");
        Check((string)(await Get(driver, a))["text"]! == "# EX01\n\nnew text, new news\n", "the PowerShell example replaced both occurrences");

        (int exit, string stdout, string stderr) py;
        try { py = RunTool("python", Path.Combine(examples, "typedown_client.py"), "--endpoint", endpoint, "replace-text", a, "news", "notes"); }
        catch (System.ComponentModel.Win32Exception) { notes.Add("no python on this machine: the Python example was not run"); return; }
        notes.Add($"python exit {py.exit}: {py.stdout.Trim()} {py.stderr.Trim()}");
        Check(py.exit == 0, "the Python example writes");
        Check((string)(await Get(driver, a))["text"]! == "# EX01\n\nnew text, new notes\n", "the Python example replaced the word");

        var expected = Brand.Name + ".Automation.v1." + System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        // The example as an edition ships it: add-cli (Tools/Installer) gives the copy beside the app the edition's endpoint.
        var shipped = Path.Combine(fixtures, "ex01-shipped");
        Directory.CreateDirectory(shipped);
        File.WriteAllText(Path.Combine(shipped, "typedown_client.py"),
            File.ReadAllText(Path.Combine(examples, "typedown_client.py")).Replace("Typedown.Automation.v1", Brand.Name + ".Automation.v1"));
        var name = RunTool("python", "-c", $"import sys; sys.path.insert(0, r'{shipped}'); import typedown_client; print(typedown_client.Client.default_endpoint())");
        Check(name.stdout.Trim() == expected, $"the Python example finds the application's pipe name ({name.stdout.Trim()} {name.stderr.Trim()})");
    }

    private static Task EQ01(List<string> notes)
    {
        var e2e = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var run = RunTool("python", Path.Combine(e2e, "equivalence", "scenario.py"), "--examples", Path.Combine(e2e, "examples"),
            "--endpoint", endpoint, "--workdir", Path.Combine(fixtures, "equivalence"));
        Check(run.exit == 0, "the scenario ran: " + run.stderr);
        notes.Add("TRANSCRIPT " + run.stdout);
        return Task.CompletedTask;
    }

    private static async Task C01(List<string> notes)
    {
        using var c = await Session("e2e C01");
        async Task<List<string>> Ids(string window) => ((JArray)(await c.Call("document.list", new { windowId = window }))["documents"]!).Select(d => (string)d["documentId"]!).ToList();
        var a = await Open(c, Fixture("c01-a.md", "# A\n\nalpha\n"));
        var b = await Open(c, Fixture("c01-b.md", "# B\n\nbeta\n")); // b is shown, a is a background tab
        var window = await WindowIdOf(c, b);

        // 1. A saved background document.
        var closed = await c.Call("document.close", new { documentId = a });
        Check((bool)closed["closed"]! && (string)closed["windowId"]! == window, "a saved background document closes");
        Check(!(await Ids(window)).Contains(a), "and is gone from the list");
        Check(await c.ErrorKind("document.get", new { documentId = a, consistency = "snapshot" }) == "document_not_found", "its id is not found any more");

        // 2. Unsaved: refused, still open, the text as it was.
        var r = await Revision(c, b);
        await c.Call("document.replace", new { documentId = b, baseRevision = r, text = "# B\n\nchanged\n" });
        Check(await c.ErrorKind("document.close", new { documentId = b }) == "unsaved_changes", "an unsaved document is refused");
        Check((await Ids(window)).Contains(b) && (string)(await Get(c, b))["text"]! == "# B\n\nchanged\n", "it stays open with its text");

        // 3. Saved, it closes.
        await c.Call("document.save", new { documentId = b });
        var c2 = await Open(c, Fixture("c01-c.md", "# C\n\ngamma\n"));
        await c.Call("document.focus", new { documentId = b });
        Check(await c.ErrorKind("document.close", new { documentId = b, baseRevision = 0 }) == "revision_conflict", "a stale baseRevision is a conflict");
        await c.Call("document.close", new { documentId = b, baseRevision = await Revision(c, b) });
        Check(!(await Ids(window)).Contains(b), "once saved it closes");

        // 4. A keystroke the page has not reported yet makes the document unsaved: close asks the page first.
        // The page reports a key within milliseconds, so "not reported yet" is made to happen: the page's change
        // reports are held back and go out only just before its answer to a flush - where a late report would arrive.
        // Close finds the key only if it asks the page; without asking it closed the document with the key in it.
        // The page has to show c first (closing b reloads it, and a key typed into the reload is lost).
        await Revision(c, c2);
        var cWindow = await WindowIdOf(c, c2);
        const string hold = @"(() => {
            const wv = window.chrome.webview;
            if (!wv.__send) wv.__send = wv.postMessage.bind(wv);
            window.__held = [];
            wv.postMessage = m => {
                if (typeof m === 'string' && m.includes('""name"":""MarkdownChange""')) { window.__held.push(m); return; }
                if (typeof m === 'string' && m.includes('""name"":""ContentFlushed""')) { window.__held.splice(0).forEach(h => wv.__send(h)); wv.postMessage = wv.__send; }
                return wv.__send(m);
            };
            return wv.postMessage !== wv.__send;
        })()";
        Check((bool)(await c.Call("test.editor.eval", new { windowId = cWindow, script = hold }))["result"]!, "the page's change reports can be held");
        await TypeInto(c, c2, "Z");
        var held = 0;
        for (var i = 0; i < 60 && held == 0; i++)
        {
            if (i > 0) await Task.Delay(50);
            held = (int)(await c.Call("test.editor.eval", new { windowId = cWindow, script = "window.__held.length" }))["result"]!;
        }
        if (held == 0) throw new CaseFailed($"the keystroke never reached the page; screen: {Screenshot("c01-no-keystroke")}");
        var refused = await c.ErrorKind("document.close", new { documentId = c2 });
        notes.Add($"close right after a keystroke: {refused ?? "closed"}");
        Check(refused == "unsaved_changes", "a keystroke not yet reported counts as unsaved");
        Check(((string)(await Get(c, c2))["text"]!).Contains('Z'), "and the keystroke is in the document");
        await c.Call("document.save", new { documentId = c2 });

        // 5. The window's only document: the window stays, with an empty untitled document.
        foreach (var other in (await Ids(window)).Where(id => id != c2).ToList())
        {
            var info = (JObject)(await c.Call("document.get", new { documentId = other, consistency = "snapshot" }));
            if ((bool)info["saved"]!) await c.Call("document.close", new { documentId = other });
            else notes.Add($"left open (unsaved from an earlier case): {(string?)info["path"] ?? "untitled"}");
        }
        if ((await Ids(window)).Count == 1)
        {
            await c.Call("document.close", new { documentId = c2 });
            var left = ((JArray)(await c.Call("document.list", new { windowId = window }))["documents"]!);
            Check(left.Count == 1 && left[0]!["path"]!.Type == JTokenType.Null, $"the window stays with one empty untitled document ({left.ToString(Formatting.None)})");
        }
        else notes.Add("other unsaved documents in the window: the last-document part is not reached here");
    }

    private static async Task Q02(List<string> notes)
    {
        using var host = Process.GetProcessById(hostPid);
        using var c = await Session("e2e Q02");
        var opened = (string)(await c.Call("test.window.open"))["windowId"]!;
        var window = await WindowOf(opened, c);
        await Task.Delay(200);
        var crashesBefore = UnhandledLogs(testRoot);
        PostMessage(window, 0x0010, IntPtr.Zero, IntPtr.Zero);
        for (var i = 0; i < 10 && !host.HasExited; i++) await Task.Delay(500);
        Check(!host.HasExited, "the process lives on after a window was closed while its editor was still being created");
        var crashes = UnhandledLogs(testRoot).Except(crashesBefore).ToList();
        foreach (var crash in crashes) notes.Add("unhandled: " + string.Join(" | ", File.ReadLines(crash).Where(l => l.Length > 0).Skip(4).Take(3)));
        Check(crashes.Count == 0, $"closing the window raised nothing unhandled ({crashes.Count} log(s))");
        using var again = await Session("e2e Q02 after");
        var left = ((JArray)(await again.Call("window.list"))["windows"]!).Count;
        Check(left == 1, $"one window left ({left})");
    }

    private static async Task Q01(List<string> notes)
    {
        // A host of its own, in a fresh folder: the cases before leave unsaved documents, and closing a window then
        // stops at the save question. This one has nothing unsaved. It is the last case: the suite's host goes.
        using (var previous = Process.GetProcessById(hostPid)) { previous.Kill(); previous.WaitForExit(10000); }
        var root = testRoot + "-q01";
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);
        var started = Process.Start(new ProcessStartInfo(hostExe, $"--automation-test-root \"{root}\"") { UseShellExecute = true })!;
        endpoint = await ReadEndpointFile(Path.Combine(root, "automation-endpoint.txt")) ?? throw new CaseFailed("the test host never published its endpoint");
        hostPid = started.Id;
        testRoot = root;
        await Task.Delay(3000);
        using var host = Process.GetProcessById(hostPid);
        using (var c = await Session("e2e Q01"))
        {
            var windows = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList();
            if (windows.Count < 2) windows.Add((string)(await c.Call("test.window.open"))["windowId"]!);
            notes.Add($"{windows.Count} window(s)");
            var first = await WindowOf(windows[0], c);
            var second = await WindowOf(windows[1], c);
            await Task.Delay(8000); // both editors loaded: a window closed while its web view is created is Q02
            // XamlWindow.AllWindows lists a window until the garbage collector has finalized it: the first window is
            // kept in memory after it closes, as it was, minutes later, for the reader who saw the process stay.
            await c.Call("test.window.keep", new { windowId = windows[0] });
            // Closed the way the close button closes a window (nothing unsaved here, so no question).
            PostMessage(first, 0x0010, IntPtr.Zero, IntPtr.Zero);
            // Diagnosis: second by second, is the process alive, how many main windows are shown, does a fresh
            // connection get an answer (and the old one?).
            for (var i = 1; i <= 10; i++)
            {
                await Task.Delay(1000);
                string fresh;
                try
                {
                    using var probe = await Session($"e2e Q01 probe {i}").WaitAsync(TimeSpan.FromSeconds(4));
                    fresh = $"{((JArray)(await probe.Call("window.list").WaitAsync(TimeSpan.FromSeconds(4)))["windows"]!).Count} window(s) listed";
                }
                catch (Exception e) { fresh = e.GetType().Name; }
                string old;
                try { old = $"{((JArray)(await c.Call("window.list").WaitAsync(TimeSpan.FromSeconds(4)))["windows"]!).Count} listed"; }
                catch (Exception e) { old = e.GetType().Name; }
                notes.Add($"t+{i}s: exited={host.HasExited} first window alive={IsWindow(first)} visible={IsWindowVisible(first)} second alive={IsWindow(second)}; new connection: {fresh}; old connection: {old}");
                if (i == 2) notes.Add("screen: " + Screenshot("q01-after-first-close"));
                if (host.HasExited) break;
            }
            await Task.Delay(1000); // the log is written in batches
            try
            {
                using var reader = new StreamReader(new FileStream(Path.Combine(testRoot, "logs", "debug.log"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                foreach (var line in reader.ReadToEnd().Split('\n').Where(l => (l.Contains("window") || l.Contains("automation")) && !l.StartsWith("   at ") && !l.Contains("FileDropTarget")).TakeLast(12))
                    notes.Add("log: " + line.Trim());
            }
            catch (Exception e) { notes.Add("no log: " + e.Message); }
            Check(!host.HasExited, "the process stays while a window is open");
            List<string> left;
            try { left = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList(); }
            catch (Exception e) when (e is IOException || e is ObjectDisposedException)
            {
                notes.Add($"the connection broke after the first close ({e.Message})");
                throw;
            }
            Check(left.Count == 1 && left[0] == windows[1], $"one window left ({string.Join(", ", left)})");
            PostMessage(second, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
        var exited = host.WaitForExit(20000);
        if (exited) notes.Add("the process ended");
        else { host.Kill(); host.WaitForExit(10000); }
        // Closing the windows raised nothing unhandled (a control unloading after its window's services were disposed did).
        var crashes = UnhandledLogs(testRoot);
        foreach (var crash in crashes) notes.Add("unhandled: " + string.Join(" | ", File.ReadLines(crash).Where(l => l.Length > 0).Skip(4).Take(3)));
        try { await Task.Delay(1000); Directory.Delete(testRoot, true); } catch (Exception e) { notes.Add("the folder stays: " + e.Message); }
        Check(exited, "the process exits once its last window is closed (it stayed running with no window)");
        Check(crashes.Count == 0, $"closing the windows raised nothing unhandled ({crashes.Count} log(s))");
    }

    /// <summary>The unhandled-exception logs the test host wrote under its data folder.</summary>
    private static List<string> UnhandledLogs(string root)
    {
        var logs = Path.Combine(root, "logs");
        return Directory.Exists(logs) ? Directory.GetFiles(logs, "*UnhandledException*").ToList() : new List<string>();
    }

    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);

    private static async Task R04(List<string> notes)
    {
        string u1, u2, t;
        var titled = Fixture("r04-t.md", "# T\n\nsaved\n");
        using (var c = await Session("e2e R04 before"))
        {
            var created = await c.Call("document.create", new { text = "# U1\n\nfirst untitled\n", reveal = "document" });
            u1 = (string)created["documentId"]!;
            u2 = (string)(await c.Call("document.create", new { text = "# U2\n\nsecond untitled\n", reveal = "document" }))["documentId"]!;
            t = await Open(c, titled);
            await c.Call("document.replace", new { documentId = t, baseRevision = await Revision(c, t), text = "# T\n\nedited, not saved\n" });
            await c.Call("document.focus", new { documentId = u2 }); // u1 and t are background tabs now
        }
        // The backups exist, with each document's own text, before the host dies.
        var backup = Path.Combine(testRoot, "data", "Backup");
        string Untitled(string id) => Path.Combine(backup, $"untitled_{id}.md");
        using (var c = await Session("e2e R04 backup"))
        {
            // One backup pass now, as the save timer would do within five seconds.
            var pass = await c.Call("test.backup.run");
            Check(((JArray)pass["windows"]!).All(w => (bool?)w["ok"] == true), "the backup pass succeeded in every window: " + pass.ToString(Formatting.None));
        }
        notes.Add($"u1={u1} u2={u2} t={t}");
        Check(File.Exists(Untitled(u1)) && Disk(Untitled(u1)) == "# U1\n\nfirst untitled\n", $"the first untitled document (a background tab) has its own backup ({(File.Exists(Untitled(u1)) ? JsonConvert.SerializeObject(Disk(Untitled(u1))) : "missing")})");
        Check(File.Exists(Untitled(u2)) && Disk(Untitled(u2)) == "# U2\n\nsecond untitled\n", "the second untitled document has its own backup");
        var titledBackup = Directory.GetFiles(backup, "*_r04-t.md").FirstOrDefault();
        Check(titledBackup != null && Disk(titledBackup) == "# T\n\nedited, not saved\n", "the background titled document has its backup");

        // The active document's backup is not written again while its text stays the same (the review's P2: it was
        // rewritten every five seconds), and is when the text changes.
        using (var c = await Session("e2e R04 backup again"))
        {
            var written = File.GetLastWriteTimeUtc(Untitled(u2));
            await Task.Delay(1500);
            await c.Call("test.backup.run");
            Check(File.GetLastWriteTimeUtc(Untitled(u2)) == written, $"an unchanged active document's backup is not written again ({written:O} -> {File.GetLastWriteTimeUtc(Untitled(u2)):O})");
            await c.Call("document.replace", new { documentId = u2, baseRevision = await Revision(c, u2), text = "# U2\n\nsecond untitled, more\n" });
            await c.Call("test.backup.run");
            Check(Disk(Untitled(u2)) == "# U2\n\nsecond untitled, more\n", $"an edit to the active document goes into its backup ({JsonConvert.SerializeObject(Disk(Untitled(u2)))})");
            await c.Call("document.replace", new { documentId = u2, baseRevision = await Revision(c, u2), text = "# U2\n\nsecond untitled\n" });
            await c.Call("test.backup.run");
            Check(Disk(Untitled(u2)) == "# U2\n\nsecond untitled\n", "and the edit back too");
        }

        notes.Add("backups checked");
        // Killed, not closed: nothing gets to save or clean up.
        using (var dying = Process.GetProcessById(hostPid))
        {
            dying.Kill();
            dying.WaitForExit(10000);
        }
        notes.Add("killed");
        using var after = await StartHostAgain(notes, "e2e R04 after");
        // The recovery question: answered as a person would, with Enter (Recover is the default button).
        JArray documents = new();
        for (var i = 0; i < 60; i++)
        {
            documents = (JArray)(await after.Call("document.list"))["documents"]!;
            if (documents.Any(d => (string)d["documentId"]! == u1)) break;
            var sw = Stopwatch.StartNew();
            var answered = AnswerDialog();
            notes.Add($"dialog attempt {i}: {(answered ? "answered" : lastDialogProblem[..Math.Min(300, lastDialogProblem.Length)])} ({sw.ElapsedMilliseconds} ms)");
            await Task.Delay(250);
        }
        if (!documents.Any(d => (string)d["documentId"]! == u1)) throw new CaseFailed("the recovery question was not answered: " + lastDialogProblem);
        async Task<string> TextOf(string id) => (string)(await Get(after, id))["text"]!;
        Check(documents.Any(d => (string)d["documentId"]! == u1) && documents.Any(d => (string)d["documentId"]! == u2), "both untitled documents came back with their ids");
        Check(await TextOf(u1) == "# U1\n\nfirst untitled\n", "the first untitled document has its own text");
        Check(await TextOf(u2) == "# U2\n\nsecond untitled\n", "the second untitled document has its own text");
        // The titled one comes back when opened again (its backup is matched by path) - the open asks, Enter recovers.
        var reopening = after.Call("document.open", new { path = titled, reveal = "document" });
        for (var i = 0; i < 60 && !reopening.IsCompleted; i++) { AnswerDialog(); await Task.Delay(250); }
        var reopened = (string)(await reopening)["documentId"]!;
        Check(await TextOf(reopened) == "# T\n\nedited, not saved\n", "the titled document recovers its unsaved text");
        Check(Disk(titled) == "# T\n\nsaved\n", "and its file was never written");
        notes.Add($"recovered {u1[..6]} {u2[..6]} and {Path.GetFileName(titled)}");
    }

    /// <summary>
    /// The test host started again on the same test root, after it was killed or exited (R04, KU01): connected, the
    /// session initialized and its first window up. The endpoint file of the one before is deleted first.
    /// </summary>
    private static async Task<Client> StartHostAgain(List<string> notes, string session)
    {
        File.Delete(Path.Combine(testRoot, "automation-endpoint.txt"));
        // Shell-started: a child started directly would inherit this driver's redirected output, and the script
        // running the driver would then wait for the test host to exit before it could finish.
        var restarted = Process.Start(new ProcessStartInfo(hostExe, $"--automation-test-root \"{testRoot}\"") { UseShellExecute = true })!;
        hostPid = restarted.Id;
        notes.Add($"restarted pid {hostPid}");
        var restartedEndpoint = await ReadEndpointFile(Path.Combine(testRoot, "automation-endpoint.txt")) ?? throw new CaseFailed("the restarted host never published its endpoint");
        Check(restartedEndpoint == endpoint, $"the restarted host listens on the same endpoint as before ({restartedEndpoint} vs {endpoint})");
        var listenError = Path.Combine(testRoot, "automation-endpoint-error.txt");
        Client? client = null;
        for (var i = 0; i < 30 && client == null; i++)
        {
            if (File.Exists(listenError)) throw new CaseFailed("the restarted host could not listen: " + File.ReadAllText(listenError));
            try { client = await Connect(); }
            catch (TimeoutException) { }
        }
        if (client == null) throw new CaseFailed("the restarted host never accepted a connection");
        notes.Add("connected");
        await Initialize(client, session);
        await WaitForWindow(client);
        notes.Add("window up");
        return client;
    }

    // The real print preview (the web view's own, File > Print: Alt+Shift+P) under Dracula: what the reader sees, as screenshots - a
    // headless browser's print media was measured before, and the reader still saw the theme's colours.
    private static async Task PP01(List<string> notes)
    {
        using var c = await Session("e2e PP01");
        var id = await Open(c, Fixture("pp01.md", "# PP01 heading\n\nSome **text** with a [link](https://example.com) and `inline code`.\n\n> A quotation.\n\n- [x] a ticked task\n- [ ] an open one\n\n```js\nconst answer = 42; // a comment\nfunction f(x) { return x * 2 }\n```\n\n| a | b |\n|---|---|\n| 1 | 2 |\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var theme = (string?)(await c.Call("test.settings.get", new { windowId, name = "CustomTheme" }))["value"];
        try
        {
            await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = "dracula" });
            await Task.Delay(1500);
            notes.Add("the window: " + Screenshot("pp01-window"));
            notes.Add("stylesheets: " + (await c.Call("test.editor.eval", new { windowId, script = "[...document.querySelectorAll('link[rel=stylesheet],style')].map(e => (e.id || e.tagName) + '[' + (e.media || 'all') + '] ' + (e.href ? e.href.split('/').slice(-3).join('/') : e.textContent.length + ' chars') + (e.textContent && e.textContent.includes('ff79c6') ? ' (has ff79c6)' : '')).join(' | ')" }))["result"]);
            // Where the web view is on screen (physical pixels): the preview is drawn over it, whatever the window's size.
            var view = await c.Call("test.editor.eval", new { windowId, script = "[innerWidth, innerHeight]" });
            var topLeft = await c.Call("test.editor.screenPoint", new { windowId, x = 0, y = 0 });
            var bottomRight = await c.Call("test.editor.screenPoint", new { windowId, x = (int)view["result"]![0]!, y = (int)view["result"]![1]! });
            await Activate(window);
            await c.Call("test.editor.focus", new { windowId });
            await Task.Delay(300);
            Chord("Alt+Shift+P");
            await Task.Delay(5000);
            notes.Add("the print preview: " + Screenshot("pp01-preview"));
            // The page's margins in the preview: the band at its top (the date and the title printed in it) and the strip
            // right of the text - they were the web view's colour, the theme's (Dracula's dark), around the white page.
            SetProcessDpiAwarenessContext(new IntPtr(-4));
            var w = (Left: (int)topLeft["x"]!, Top: (int)topLeft["y"]!, Right: (int)bottomRight["x"]!, Bottom: (int)bottomRight["y"]!);
            int width = w.Right - w.Left, height = w.Bottom - w.Top;
            notes.Add($"the web view on screen: {w.Left},{w.Top} - {w.Right},{w.Bottom}");
            double Dark(int left, int top, int right, int bottom)
            {
                using var shot = new System.Drawing.Bitmap(right - left, bottom - top);
                using (var g = System.Drawing.Graphics.FromImage(shot)) g.CopyFromScreen(left, top, 0, 0, shot.Size);
                int dark = 0, all = 0;
                for (var x = 0; x < shot.Width; x += 3)
                    for (var y = 0; y < shot.Height; y += 3)
                    {
                        var p = shot.GetPixel(x, y);
                        all++;
                        if (0.299 * p.R + 0.587 * p.G + 0.114 * p.B < 100) dark++;
                    }
                return all == 0 ? 0 : dark * 100.0 / all;
            }
            // The preview is right of the print dialog (about the web view's left 30%); its scroll bar and a dimmed frame take
            // the web view's last 40 or so pixels.
            var band = Dark(w.Left + (int)(width * 0.40), w.Top + 8, w.Right - (int)(width * 0.06), w.Top + 40);
            var strip = Dark(w.Right - 70, w.Top + (int)(height * 0.30), w.Right - 46, w.Top + (int)(height * 0.70));
            notes.Add($"dark in the preview's top margin {band:0}%, in its right margin {strip:0}%");
            Check(band < 30 && strip < 10, $"the preview's margins are white, not the theme's colour (top {band:0}% dark, right {strip:0}%)");
            Check(LogLines("editor: printing starts").Count > 0, "the host was told the page is printed");
            Chord("Esc");
            await Task.Delay(1500);
            Check(LogLines("editor: printing ends").Count > 0, "and told when the preview closed, the theme's colour back");
        }
        finally
        {
            try { Chord("Esc"); } catch { }
            await c.Call("test.settings.set", new { windowId, name = "CustomTheme", value = theme ?? "" });
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // Leaving a very long document: the page took half a second and more to put it away, the old document still on
    // screen (and scrollable) meanwhile. Covered at once in the page's colour, uncovered when the next one is there.
    private static async Task CV01(List<string> notes)
    {
        using var c = await Session("e2e CV01");
        var longText = "# CV01 long\n\n" + string.Concat(Enumerable.Range(0, 2600).Select(i => $"Paragraph {i}: " + string.Join(" ", Enumerable.Repeat("words", 15)) + ".\n\n"));
        var small = await Open(c, Fixture("cv01-small.md", "# CV01 small\n\nshort\n"));
        var windowId = await WindowIdOf(c, small);
        var big = await Open(c, Fixture("cv01-long.md", longText));
        async Task<JToken> State() => await c.Call("test.webview.state", new { windowId });
        async Task<(bool Seen, int Shown)> Watch(Func<Task> leave)
        {
            var before = (int)(await State())["coversShown"]!;
            var seen = false;
            var leaving = leave();
            while (!leaving.IsCompleted)
            {
                if ((bool?)(await State())["leavingCover"] == true) seen = true;
                await Task.Delay(15);
            }
            await leaving;
            return (seen, (int)(await State())["coversShown"]! - before);
        }
        try
        {
            await Task.Delay(3000);
            notes.Add($"the long document: {longText.Length} chars");
            var (seen, shown) = await Watch(() => c.Call("document.focus", new { documentId = small }));
            await Task.Delay(800);
            var after = await State();
            notes.Add($"switched away: seen {seen}, covers {shown}, covered after {after["leavingCover"]}");
            Check(shown == 1, "switched away from the long document, the page is covered once");
            Check((bool?)after["leavingCover"] == false, "and uncovered once the next document is on the page");
            Check(((string?)(await Get(c, small))["text"] ?? "").Contains("short"), "the next document is the one shown");

            // Closed: covered too (it is saved: nothing to ask).
            await c.Call("document.focus", new { documentId = big });
            await Task.Delay(2500);
            (seen, shown) = await Watch(() => c.Call("document.close", new { documentId = big }));
            await Task.Delay(800);
            notes.Add($"closed: covers {shown}, covered after {(await State())["leavingCover"]}");
            Check(shown == 1 && (bool?)(await State())["leavingCover"] == false, "closed, it is covered once and uncovered after");
            big = null;
        }
        finally
        {
            if (big != null) try { await c.Call("document.close", new { documentId = big }); } catch { }
            try { await c.Call("document.close", new { documentId = small }); } catch { }
        }
    }

    // The document's file written by another program while it is open: what the window does with each of the cases a
    // reader meets (Settings > General: Reload when the file changes, Ask before reloading).
    private static async Task XF01(List<string> notes)
    {
        using var c = await Session("e2e XF01");
        var aPath = Fixture("xf01-a.md", "# XF01 A\n\none\n");
        var a = await Open(c, aPath);
        var windowId = await WindowIdOf(c, a);
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        async Task Set(string name, object value) => await c.Call("test.settings.set", new { windowId, name, value });
        async Task<string> TextOf(string id) => (string)(await Get(c, id))["text"]!;
        async Task<bool> SavedOf(string id) => (bool)(await Get(c, id))["saved"]!;
        async Task<string> TextWhen(string id, Func<string, bool> ok) { var t = await TextOf(id); for (var i = 0; i < 25 && !ok(t); i++) { await Task.Delay(200); t = await TextOf(id); } return t; }
        var autoReload = await Setting("AutoReload");
        var askBefore = await Setting("AskBeforeReload");
        var reloadUnsaved = await Setting("ReloadUnsavedWithoutAsking");
        string? b = null, other = null;
        try
        {
            await Set("AutoReload", true);
            await Set("AskBeforeReload", true);
            await Set("ReloadUnsavedWithoutAsking", false);
            await Task.Delay(500);

            // Unchanged here: asked, reloaded. Once (W10, 2026-11-04, right after R04 started the host again) the write
            // brought nothing at all - no question, nothing in the log. Still a failure (the run's log is kept then: its
            // 'watch:' and 'external change:' lines say whether the event came and why it was passed over); written once
            // more to tell a watcher that is dead from one write it missed.
            File.WriteAllText(aPath, "# XF01 A\n\ntwo\n");
            string? title, content;
            var firstAsked = true;
            try { (title, content) = await PressDialogButton(c, windowId, DialogButton.Primary, 6000); }
            catch (CaseFailed)
            {
                firstAsked = false;
                File.WriteAllText(aPath, "# XF01 A\n\ntwo\n\n");
                try { (title, content) = await PressDialogButton(c, windowId, DialogButton.Primary, 6000); notes.Add("NOT ASKED after the first write; the second one was"); }
                catch (CaseFailed) { notes.Add("NOT ASKED after either write: the file is not watched"); throw; }
            }
            Check(firstAsked, "the first change written outside is offered (see the log's 'watch:' and 'external change:' lines)");
            notes.Add($"unchanged here: '{title}' / '{content}'");
            var reloaded = await TextWhen(a, t => t.Contains("two"));
            Check(reloaded.Contains("two") && await SavedOf(a), "unchanged here, the file changed outside is offered and reloaded, saved");

            // Changed here too: asked (what is unsaved would go), Keep keeps it.
            await c.Call("document.replace", new { documentId = a, baseRevision = await Revision(c, a), text = "# XF01 A\n\nmine\n" });
            await Task.Delay(500);
            File.WriteAllText(aPath, "# XF01 A\n\nthree\n");
            (title, content) = await PressDialogButton(c, windowId, DialogButton.Close, 6000);
            notes.Add($"changed here: '{title}' / '{content}'");
            await Task.Delay(500);
            Check((await TextOf(a)).Contains("mine") && !await SavedOf(a), "with changes here, Keep keeps them, unsaved");
            // Saved over the file, so it closes without asking.
            await c.Call("document.save", new { documentId = a, baseRevision = await Revision(c, a) });
            await Task.Delay(1200);

            // Without asking: reloaded at once, no dialog.
            await Set("AskBeforeReload", false);
            File.WriteAllText(aPath, "# XF01 A\n\nfour\n");
            var quiet = await TextWhen(a, t => t.Contains("four"));
            string? asked = null;
            try { asked = (string?)(await c.Call("test.dialog.press", new { windowId, button = "close" }))["title"]; } catch (JsonRpcRemoteException) { }
            Check(quiet.Contains("four") && asked == null, $"without asking, reloaded at once and nothing asked ({asked})");

            // Without asking, with changes here, the new switch still off: what turning the asking off always meant -
            // a document with changes of the reader's own is still asked about.
            await c.Call("document.replace", new { documentId = a, baseRevision = await Revision(c, a), text = "# XF01 A\n\nmine asked\n" });
            await Task.Delay(500);
            File.WriteAllText(aPath, "# XF01 A\n\nfive asked\n");
            (title, content) = await PressDialogButton(c, windowId, DialogButton.Close, 6000);
            notes.Add($"changes here, asking off, the new switch off: '{title}' / '{content}'");
            Check((await TextOf(a)).Contains("mine asked") && !await SavedOf(a), "with the new switch off, a change made here is still asked about (the asking's old meaning)");
            // Saved over the file, so the next change finds nothing unsaved.
            await c.Call("document.save", new { documentId = a, baseRevision = await Revision(c, a) });
            await Task.Delay(1000);

            // ... and with the new switch on: one more switch, not only for a document with nothing unsaved. No dialog,
            // the disk's text loaded at once, the reader's kept as a copy and one undo step back (the user, 2026-11-22).
            await Set("ReloadUnsavedWithoutAsking", true);
            var keptFolder = Path.Combine(testRoot, "data", "Backup", "Kept");
            var keptBefore = Directory.Exists(keptFolder) ? Directory.GetFiles(keptFolder).ToHashSet() : new HashSet<string>();
            string? KeptMine()
            {
                if (!Directory.Exists(keptFolder)) return null;
                return Directory.GetFiles(keptFolder).Where(f => !keptBefore.Contains(f) && Path.GetFileName(f).StartsWith("xf01") && File.ReadAllText(f).Contains("mine five")).FirstOrDefault();
            }
            await c.Call("document.replace", new { documentId = a, baseRevision = await Revision(c, a), text = "# XF01 A\n\nmine five\n" });
            await Task.Delay(500);
            File.WriteAllText(aPath, "# XF01 A\n\nfive\n");
            var silently = await TextWhen(a, t => t.Contains("five") && !t.Contains("mine five"));
            JToken? silentAsked = null;
            try { silentAsked = await c.Call("test.dialog.press", new { windowId, button = "none" }); } catch (JsonRpcRemoteException) { }
            notes.Add($"changed here, asking off: the text {JsonConvert.SerializeObject(silently)}, {(silentAsked == null ? "nothing asked" : $"asked '{silentAsked["title"]}'")}");
            Check(silently.Contains("five") && !silently.Contains("mine five") && silentAsked == null && await SavedOf(a),
                "with changes here and asking off, the file changed outside is loaded at once with no dialog, saved");
            var mineKept = KeptMine();
            for (var i = 0; i < 20 && mineKept == null; i++) { await Task.Delay(200); mineKept = KeptMine(); }
            notes.Add("the reader's version kept as: " + (mineKept == null ? "(none)" : Path.GetFileName(mineKept)));
            Check(mineKept != null, "the reader's changes are kept as a copy before the disk's text replaces them");
            await c.Call("document.undo", new { documentId = a, baseRevision = await Revision(c, a), reveal = "document" });
            var undoneQuietly = await TextWhen(a, t => t.Contains("mine five"));
            Check(undoneQuietly.Contains("mine five") && !await SavedOf(a), "one undo brings the reader's changes back, unsaved");
            // Saved, then the file written back to "four" (silently loaded too), as the rest of the case expects.
            await c.Call("document.save", new { documentId = a, baseRevision = await Revision(c, a) });
            await Task.Delay(1000);
            File.WriteAllText(aPath, "# XF01 A\n\nfour\n");
            await TextWhen(a, t => t.Contains("four") && !t.Contains("mine five"));
            await Set("AskBeforeReload", true);

            // A tab in the background: asked when it is shown again.
            var bPath = Fixture("xf01-b.md", "# XF01 B\n\nfirst\n");
            b = await Open(c, bPath);
            other = await Open(c, Fixture("xf01-c.md", "# XF01 C\n"));
            await Task.Delay(800);
            File.WriteAllText(bPath, "# XF01 B\n\nchanged while away\n");
            await Task.Delay(1500);
            // Shown: the switch asks before it is done (document.focus answers once the question has been).
            var focusing = Task.Run(() => c.Call("document.focus", new { documentId = b }));
            (title, content) = await PressDialogButton(c, windowId, DialogButton.Primary, 8000);
            await focusing;
            notes.Add($"background tab: '{title}'");
            Check((await TextWhen(b, t => t.Contains("changed while away"))).Contains("changed while away"), "a tab changed in the background is offered again when shown, and reloaded");

            // Deleted outside: the document turns unsaved (what it holds is no longer on disk).
            await c.Call("document.focus", new { documentId = a });
            await Task.Delay(800);
            File.Delete(aPath);
            var unsaved = false;
            for (var i = 0; i < 25 && !unsaved; i++) { await Task.Delay(200); unsaved = !await SavedOf(a); }
            Check(unsaved && (await TextOf(a)).Contains("four"), "deleted outside, the document keeps its text and turns unsaved");
            // Back on disk, so it closes without asking.
            await c.Call("document.save", new { documentId = a, baseRevision = await Revision(c, a) });
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await Set("AutoReload", autoReload);
            await Set("AskBeforeReload", askBefore);
            await Set("ReloadUnsavedWithoutAsking", reloadUnsaved);
            foreach (var id in new[] { other, b, a })
                if (id != null) try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // The file changed on disk while the document has changes of the reader's own: neither version is lost (a reader,
    // 2026-11-04: "only the changes before can be thrown away?"). Before, Enter reloaded and the reader's text was gone with
    // no undo and no backup; Keep and then a save wrote over the other version, kept nowhere; a change inside the second
    // after a save of the app's own was never seen and written over; an auto-save while the question was open wrote first.
    private static async Task XF02(List<string> notes)
    {
        using var c = await Session("e2e XF02");
        var path = Fixture("xf02.md", "# XF02\n\none\n");
        var id = await Open(c, path);
        var windowId = await WindowIdOf(c, id);
        async Task<JToken> Setting(string name) => (await c.Call("test.settings.get", new { windowId, name }))["value"]!;
        async Task Set(string name, object value) => await c.Call("test.settings.set", new { windowId, name, value });
        async Task<string> TextOf() => ((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n");
        async Task<bool> SavedOf() => (bool)(await Get(c, id))["saved"]!;
        async Task<string> TextWhen(Func<string, bool> ok) { var t = await TextOf(); for (var i = 0; i < 25 && !ok(t); i++) { await Task.Delay(200); t = await TextOf(); } return t; }
        string Disk() => File.ReadAllText(path).Replace("\r\n", "\n");
        async Task Replace(string text) { await c.Call("document.replace", new { documentId = id, baseRevision = await Revision(c, id), text }); await Task.Delay(400); }
        // The question, once it is up: what it says and which button Enter presses; nothing pressed.
        async Task<JToken> Asked(int timeoutMs = 6000)
        {
            JToken? open = null;
            if (!await Eventually(async () => { try { open = await c.Call("test.dialog.press", new { windowId, button = "none" }); return true; } catch (JsonRpcRemoteException) { return false; } }, timeoutMs, 150))
                throw new CaseFailed("no question about the file changed on disk came");
            return open!;
        }
        // The copies kept of the versions not kept, newest last; and one's text found by whose it is and what it says.
        var kept = Path.Combine(testRoot, "data", "Backup", "Kept");
        var keptBefore = Directory.Exists(kept) ? Directory.GetFiles(kept).ToHashSet() : new HashSet<string>();
        string? KeptNow(string label, string words) =>
            (Directory.Exists(kept) ? Directory.GetFiles(kept) : Array.Empty<string>())
                .Where(f => !keptBefore.Contains(f) && Path.GetFileName(f).StartsWith("xf02 ") && Path.GetFileNameWithoutExtension(f).Contains(label) && File.ReadAllText(f).Contains(words))
                .FirstOrDefault();
        // Written as the question closes: given a few seconds.
        async Task<string?> KeptWith(string label, string words) { var f = KeptNow(label, words); for (var i = 0; i < 20 && f == null; i++) { await Task.Delay(200); f = KeptNow(label, words); } return f; }
        var autoReload = await Setting("AutoReload");
        var askBefore = await Setting("AskBeforeReload");
        var autoSave = await Setting("AutoSave");
        var window = await WindowOf(windowId, c);
        try
        {
            await Set("AutoReload", true);
            await Set("AskBeforeReload", true);
            await Set("AutoSave", false);
            await Task.Delay(500);

            // 1. Changed here and there: a real Enter presses the default, which keeps the reader's (it reloaded); nothing
            //    is typed into the document (the editor kept the keyboard while the question was up, and Enter made a new
            //    line there - W10, 2026-11-04); the disk's version is kept as a copy; the save after it writes the reader's.
            await Replace("# XF02\n\nmine one\n");
            File.WriteAllText(path, "# XF02\n\ntheirs one\n");
            var question = await Asked();
            notes.Add($"asked: '{question["title"]}' / '{question["content"]}' - buttons '{question["primary"]}' / '{question["close"]}', default {question["defaultButton"]}");
            Check((string?)question["defaultButton"] == "close" && ((string?)question["content"] ?? "").Contains(kept), "the question's default is to keep the reader's, and it says where the other version goes");
            await Activate(window);
            await Task.Delay(500);
            Chord("Enter");
            await Task.Delay(800);
            JToken? stillAsked = null;
            try { stillAsked = await c.Call("test.dialog.press", new { windowId, button = "none" }); } catch (JsonRpcRemoteException) { }
            var afterEnter = await TextOf();
            notes.Add($"after Enter: the question {(stillAsked == null ? "closed" : "still open")}, the text {JsonConvert.SerializeObject(afterEnter)}");
            Check(stillAsked == null, "a real Enter answers the question (the keyboard is the question's, not the editor's)");
            Check(afterEnter.TrimEnd('\n') == "# XF02\n\nmine one" && !await SavedOf(), "Enter keeps the reader's changes, unsaved, and types nothing into the document");
            if (stillAsked != null) await PressDialogButton(c, windowId, DialogButton.Close);
            var theirsKept = await KeptWith("on disk", "theirs one");
            notes.Add("the disk's version kept as: " + (theirsKept == null ? "(none)" : Path.GetFileName(theirsKept)));
            Check(theirsKept != null, "the disk's version is kept as a copy");
            await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) });
            await Task.Delay(1200);
            Check(Disk().Contains("mine one"), "the save after Keep writes the reader's");

            // 2. Reload: the disk's text, the reader's kept as a copy and one undo away.
            await Replace("# XF02\n\nmine two\n");
            File.WriteAllText(path, "# XF02\n\ntheirs two\n");
            await Asked();
            await PressDialogButton(c, windowId, DialogButton.Primary);
            var reloaded = await TextWhen(t => t.Contains("theirs two"));
            Check(reloaded.Contains("theirs two") && await SavedOf(), "Reload shows the disk's text, saved");
            Check(await KeptWith("unsaved", "mine two") != null, "the reader's version is kept as a copy");
            await Task.Delay(800);
            await c.Call("document.undo", new { documentId = id, baseRevision = await Revision(c, id), reveal = "document" });
            var undone = await TextWhen(t => t.Contains("mine two"));
            notes.Add("after Reload and an undo: " + undone.Replace("\n", "\\n"));
            Check(undone.Contains("mine two") && !await SavedOf(), "after Reload, an undo brings the reader's changes back, unsaved");

            // 3. Written by another program inside the second after a save of the app's own: once that second is over the
            //    file is looked at and the reader asked (the event was dropped for good before, and the next save wrote over
            //    it - R06).
            await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) });
            File.WriteAllText(path, "# XF02\n\ntheirs three\n");
            await Asked();
            await PressDialogButton(c, windowId, DialogButton.Primary);
            Check((await TextWhen(t => t.Contains("theirs three"))).Contains("theirs three"), "a change inside the second after our own save is offered once it is over");

            // 4. Not seen at all (reloading off while it was written): the API's save does not write over it - refused
            //    with the reason - and the reader is asked even so; kept theirs, the other is kept as a copy.
            await Set("AutoReload", false);
            await Task.Delay(300);
            File.WriteAllText(path, "# XF02\n\ntheirs four\n");
            await Replace("# XF02\n\nmine four\n");
            JToken? refusal = null;
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); }
            catch (JsonRpcRemoteException e) { refusal = e.ErrorData; }
            notes.Add($"document.save over a change not seen: {refusal?.ToString(Newtonsoft.Json.Formatting.None) ?? "saved"}");
            Check((string?)refusal?["kind"] == "save_failed" && (string?)refusal?["reason"] == "changed_on_disk", "the API's save over a change not seen is refused with the reason");
            Check(Disk().Contains("theirs four"), "and the other program's version is not written over");
            await Asked();
            await PressDialogButton(c, windowId, DialogButton.Close);
            Check(await KeptWith("on disk", "theirs four") != null, "the reader is asked (reloading off too); kept theirs, the disk's version is kept as a copy");
            await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) });
            await Task.Delay(1200);
            Check(Disk().Contains("mine four"), "then saved, it is the reader's");

            // 5. The same by hand (Ctrl+S): asked - Cancel the default, writing nothing; Keep mine writes it and keeps the
            //    other.
            File.WriteAllText(path, "# XF02\n\ntheirs five\n");
            await Replace("# XF02\n\nmine five\n");
            await c.Call("test.editor.focus", new { windowId });
            await Activate(window);
            await Task.Delay(300);
            Chord("Ctrl+S");
            var byHand = await Asked();
            notes.Add($"saved by hand over it: '{byHand["primary"]}' / '{byHand["secondary"]}' / '{byHand["close"]}', default {byHand["defaultButton"]}");
            Check((string?)byHand["defaultButton"] == "close", "a save by hand over a change not seen asks, Cancel the default");
            await PressDialogButton(c, windowId, DialogButton.Close);
            await Task.Delay(800);
            Check(Disk().Contains("theirs five") && !await SavedOf(), "Cancel writes nothing");
            Chord("Ctrl+S");
            await Asked();
            await PressDialogButton(c, windowId, DialogButton.Primary);
            await Task.Delay(1200);
            Check(Disk().Contains("mine five") && await KeptWith("on disk", "theirs five") != null, "Keep mine writes the reader's and keeps the other as a copy");
            await Set("AutoReload", true);
            await Task.Delay(1500);

            // 6. Auto-save on: nothing written while the question is open; kept, it writes the reader's.
            await Task.Delay(1500);
            await Set("AutoSave", true);
            await Replace("# XF02\n\nmine six\n");
            File.WriteAllText(path, "# XF02\n\ntheirs six\n");
            await Asked();
            await Task.Delay(7000);
            Check(Disk().Contains("theirs six"), "while the question is open, auto-save writes nothing");
            await PressDialogButton(c, windowId, DialogButton.Close);
            var written = false;
            for (var i = 0; i < 40 && !written; i++) { await Task.Delay(250); written = Disk().Contains("mine six"); }
            Check(written && await KeptWith("on disk", "theirs six") != null, "kept, auto-save writes the reader's, the other kept as a copy");
        }
        finally
        {
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await Set("AutoSave", autoSave);
            await Set("AutoReload", autoReload);
            await Set("AskBeforeReload", askBefore);
            try { await c.Call("document.save", new { documentId = id, baseRevision = await Revision(c, id) }); } catch { }
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // A narrow window (the settings' small and medium layouts): the scroll bar is drawn over the content, and the items
    // went under it - their right edge, the boxes and switches there, behind the bar.
    private static async Task SS01(List<string> notes)
    {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        using var c = await Session("e2e SS01");
        var id = await Open(c, Fixture("ss01.md", "# SS01\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        GetWindowRect(window, out var placed);
        try
        {
            foreach (var width in new[] { 900, 640 })
            {
                await c.Call("window.setView", new { windowId, bounds = new { x = 40, y = 40, width, height = 700 } });
                await c.Call("test.window.navigate", new { windowId, route = "Settings/Editor" });
                var box = await WaitFor(window, "FontFamilyBox", 5000);
                await Task.Delay(800);
                // The page that scrolls (the font box's parent in the automation tree: a setting's card has no peer), and
                // how far from its right edge the box ends: its card's own padding, then the room left for the scroll bar
                // (16 px, drawn over the page's right edge when shown).
                System.Windows.Rect? viewer = null;
                for (var node = System.Windows.Automation.TreeWalker.RawViewWalker.GetParent(box); node != null && viewer == null; node = System.Windows.Automation.TreeWalker.RawViewWalker.GetParent(node))
                    if (node.TryGetCurrentPattern(System.Windows.Automation.ScrollPattern.Pattern, out _)) viewer = node.Current.BoundingRectangle;
                var scale = GetDpiForWindow(window) / 96.0;
                // The page may be wider than the window shows (a narrow one): its right edge, or the window's inside border.
                GetWindowRect(window, out var shown);
                var edge = viewer == null ? 0 : Math.Min(viewer.Value.Right, shown.Right - 8 * scale);
                var room = viewer == null ? -1 : (edge - box.Current.BoundingRectangle.Right) / scale;
                notes.Add($"{width}: page {viewer}, font box {box.Current.BoundingRectangle}, room right of the box {room:0.#} px");
                Check(viewer != null, $"{width}: the page that scrolls is found");
                Check(room >= 24, $"{width}: the box ends {room:0.#} px from the page's right edge, clear of the scroll bar's 16 px");
                await c.Call("test.window.navigate", new { windowId, route = "Main" });
                await Task.Delay(500);
            }
        }
        finally
        {
            try { await c.Call("test.window.navigate", new { windowId, route = "Main" }); } catch { }
            await c.Call("window.setView", new { windowId, bounds = new { x = placed.Left, y = placed.Top, width = placed.Right - placed.Left, height = placed.Bottom - placed.Top } });
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    // A reader asked to close with documents unsaved and find them again on the next start, as Notepad++ does (Settings >
    // Keep unsaved changes when closing). Closed, not killed: every window closes without asking, the app exits, and
    // started again it has the titled document's edit and the untitled document back, both still unsaved, without a
    // recovery question.
    // The settings opened on About (Help > About), the reader moves to General and changes the interface language there:
    // the settings page is built again in the new language - on General, where the reader was. It went back to About,
    // the section the settings had been opened on.
    private static async Task LS01(List<string> notes)
    {
        using var c = await Session("e2e LS01");
        var id = await Open(c, Fixture("ls01.md", "# LS01\n"));
        var windowId = await WindowIdOf(c, id);
        var window = await WindowOf(windowId, c);
        var language = (string)(await c.Call("test.settings.get", new { windowId, name = "Language" }))["value"]!;
        try
        {
            await c.Call("test.window.navigate", new { windowId, route = "Settings/About" });
            await Task.Delay(800);
            // General picked in the settings' pane, as a person does: the route Settings/General is Ctrl+,'s, which leaves
            // settings that are open from any section (dbb4bc39).
            await Activate(window);
            var generalNav = await WaitFor(window, "SettingsNavGeneral");
            ((System.Windows.Automation.SelectionItemPattern)generalNav.GetCurrentPattern(System.Windows.Automation.SelectionItemPattern.Pattern)).Select();
            await WaitFor(window, "KeepUnsavedOnCloseToggle");
            var other = language == "ja" ? "en" : "ja";
            await c.Call("test.settings.set", new { windowId, name = "Language", value = other });
            await Task.Delay(2000);
            var general = FindIn(window, "KeepUnsavedOnCloseToggle") != null;
            notes.Add($"language {language} -> {other}; General shown after: {general}");
            Check(general, "the settings are built again on General, where the language was changed");
        }
        finally
        {
            await c.Call("test.settings.set", new { windowId, name = "Language", value = language });
            await Task.Delay(1000);
            await c.Call("test.window.navigate", new { windowId, route = "Main" });
            try { await c.Call("document.close", new { documentId = id }); } catch { }
        }
    }

    private static async Task KU01(List<string> notes)
    {
        var titled = Fixture("ku01.md", "# KU01\n\nsaved\n");
        string t, u;
        // The process held before its windows close: it ends at once after the last one (Environment.Exit), and asked
        // for by its id afterwards it was not there to give its exit code.
        using var host = Process.GetProcessById(hostPid);
        // Its handle opened now: a process object that never had one cannot give the exit code after the process ended.
        _ = host.Handle;
        using (var c = await Session("e2e KU01 before"))
        {
            t = await Open(c, titled);
            var windowId = await WindowIdOf(c, t);
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
            await c.Call("document.replace", new { documentId = t, baseRevision = await Revision(c, t), text = "# KU01\n\nedited, not saved\n" });
            u = (string)(await c.Call("document.create", new { text = "# KU01 untitled\n\nkept too\n", reveal = "document" }))["documentId"]!;
            await c.Call("document.focus", new { documentId = t });
            notes.Add($"t={t[..6]} u={u[..6]}");
            // Every window closed as a person closes it, the titled document's last (its tabs are the session kept).
            var windows = ((JArray)(await c.Call("window.list"))["windows"]!).Select(w => (string)w["windowId"]!).ToList();
            var last = windowId;
            foreach (var w in windows.Where(w => w != last).Append(last))
            {
                var handle = await WindowOf(w, c);
                PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                for (var i = 0; i < 40 && IsWindow(handle); i++) await Task.Delay(250);
                Check(!IsWindow(handle), "a window closes without asking about its unsaved documents");
            }
        }
        {
            Check(host.WaitForExit(20000), "the app exits once its windows are closed");
            // And cleanly: WinUI taken down first, the finalizer then released a control and the exit ended in 0xc000027b
            // (hp job 59, 2026-11-03) - the app gone as asked, a crash report and dump each time.
            notes.Add($"exit code 0x{host.ExitCode:x8}");
            Check(host.ExitCode == 0, $"the app exits cleanly (exit code 0x{host.ExitCode:x8})");
        }
        notes.Add("closed, exited");

        using var after = await StartHostAgain(notes, "e2e KU01 after");
        JArray documents = new();
        JToken? kept = null, untitled = null;
        // Without answering anything: no recovery question may stand between the start and the documents.
        for (var i = 0; i < 60 && (kept == null || untitled == null); i++)
        {
            documents = (JArray)(await after.Call("document.list"))["documents"]!;
            kept = documents.FirstOrDefault(d => string.Equals((string?)d["path"], titled, StringComparison.OrdinalIgnoreCase));
            untitled = documents.FirstOrDefault(d => (string)d["documentId"]! == u);
            if (kept == null || untitled == null) await Task.Delay(250);
        }
        notes.Add("after the start: " + string.Join(", ", documents.Select(d => $"{(string?)d["path"] ?? "untitled"} saved={d["saved"]}")));
        Check(kept != null, "the titled document is open again (its tab came back)");
        Check(untitled != null, "the untitled document is open again, with its id");
        var keptId = (string)kept!["documentId"]!;
        async Task<string> TextOf(string id) => ((string)(await Get(after, id))["text"]!).Replace("\r\n", "\n");
        try
        {
            Check(await TextOf(keptId) == "# KU01\n\nedited, not saved\n" && !(bool)kept["saved"]!, "the titled document has its unsaved edit, still unsaved");
            Check(await TextOf(u) == "# KU01 untitled\n\nkept too\n" && !(bool)untitled!["saved"]!, "the untitled document has its text, still unsaved");
            Check(Disk(titled) == "# KU01\n\nsaved\n", "and the file was never written");
        }
        finally
        {
            // Nothing of this case left for the next ones: the setting off, both documents closed.
            var windowId = await WindowIdOf(after, keptId);
            try { await after.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false }); } catch { }
            // Both let go. The untitled one, emptied and then closed as the window's only document, came back "could not
            // be closed": the new empty document meant to take its place was made in its own tab.
            await Discard(after, notes, keptId, u);
        }
    }

    // KU02, KU03: Keep unsaved changes when closing on, an untitled document in a tab not shown, and the web view's browser
    // process ended before the window is closed - as an update of the app does it (1.4.2.33, 2026-11-16: the close could not
    // show the untitled tab to ask about it, said so, and the window stayed, holding the update up). The window closes
    // without a question, the app exits, and both documents come back at the next start with their text.
    // KU02 closes it while the new web view's page loads: the close's flush goes to a page that cannot answer it yet, and the
    // page is in before that flush gives up (the host holds the page until the flush is lost, and waits 4 s for an answer;
    // see CloseAsTheBrowserEnds). The page was there again, the flush not answered - and the close asked about the untitled
    // tab, the window staying with "Do you want to save changes?" on it (2026-12-24, in two runs of three). KU03 closes it
    // at once, 300 ms after the browser ended.
    private static Task KU02(List<string> notes) => KeptThoughThePageWent(notes, "KU02", whilePageLoads: true);

    private static Task KU03(List<string> notes) => KeptThoughThePageWent(notes, "KU03", whilePageLoads: false);

    private static async Task KeptThoughThePageWent(List<string> notes, string name, bool whilePageLoads)
    {
        var titled = Fixture(name.ToLowerInvariant() + ".md", $"# {name}\n\nsaved\n");
        var untitledText = $"# {name} untitled\n\nkept though the page was gone\n";
        string t, u;
        using var host = Process.GetProcessById(hostPid);
        _ = host.Handle;
        using (var c = await Session($"e2e {name} before"))
        {
            t = await Open(c, titled);
            var windowId = await WindowIdOf(c, t);
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
            u = (string)(await c.Call("document.create", new { text = untitledText, reveal = "document" }))["documentId"]!;
            await Task.Delay(1500);
            await c.Call("document.focus", new { documentId = t });
            await Task.Delay(1500);
            var handle = await WindowOf(windowId, c);
            try
            {
                await CloseAsTheBrowserEnds(c, windowId, handle, notes, whilePageLoads);
                for (var i = 0; i < 60 && IsWindow(handle); i++) await Task.Delay(250);
                Check(!IsWindow(handle), "the window closes without asking, its page gone");
            }
            finally
            {
                if (whilePageLoads && IsWindow(handle)) try { await c.Call("test.editor.flushWait", new { ms = 0 }); } catch { }
            }
        }
        Check(host.WaitForExit(20000), "the app exits once its window is closed");
        notes.Add($"exit code 0x{host.ExitCode:x8}");

        using var after = await StartHostAgain(notes, $"e2e {name} after");
        JArray documents = new();
        JToken? kept = null, untitled = null;
        for (var i = 0; i < 60 && (kept == null || untitled == null); i++)
        {
            documents = (JArray)(await after.Call("document.list"))["documents"]!;
            kept = documents.FirstOrDefault(d => string.Equals((string?)d["path"], titled, StringComparison.OrdinalIgnoreCase));
            untitled = documents.FirstOrDefault(d => (string)d["documentId"]! == u);
            if (kept == null || untitled == null) await Task.Delay(250);
        }
        notes.Add("after the start: " + string.Join(", ", documents.Select(d => $"{(string?)d["path"] ?? "untitled"} saved={d["saved"]}")));
        Check(kept != null, "the titled document is open again");
        Check(untitled != null, "the untitled document is open again, with its id");
        async Task<string> TextOf(string id) => ((string)(await Get(after, id))["text"]!).Replace("\r\n", "\n");
        try
        {
            Check(await TextOf(u) == untitledText, "the untitled document has its text");
            Check(Disk(titled) == $"# {name}\n\nsaved\n", "and the titled file was never written");
        }
        finally
        {
            var keptId = (string?)kept?["documentId"];
            var windowId = keptId != null ? await WindowIdOf(after, keptId) : null;
            if (windowId != null) try { await after.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false }); } catch { }
            await Discard(after, notes, keptId, u);
        }
    }

    /// <summary>
    /// The web view's browser process (msedgewebview2 under the host, with no --type) ended, as an update of the app ends it,
    /// and the window closed (WM_CLOSE): 300 ms after, or <paramref name="whilePageLoads"/> while the new web view's page
    /// cannot answer. For that the host holds the new page (test.editor.holdPage): its ask for its settings waits, and a
    /// flush posted to it is lost, as one posted to a page whose script has not started is. The window is closed then, and
    /// once the close's flush is lost the page is let go: it is in well before that flush gives up (the host waits 4 s for
    /// one, test.editor.flushWait).
    /// </summary>
    private static async Task CloseAsTheBrowserEnds(Client c, string windowId, IntPtr handle, List<string> notes, bool whilePageLoads)
    {
        if (whilePageLoads)
        {
            await c.Call("test.editor.flushWait", new { ms = 4000 });
            await c.Call("test.editor.holdPage", new { hold = true });
        }
        try
        {
            var killed = RunHidden("powershell.exe", "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"Name='msedgewebview2.exe' AND ParentProcessId=" + hostPid + "\\\" | Where-Object { $_.CommandLine -notlike '*--type=*' } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force; $_.ProcessId }\"");
            notes.Add("browser process ended: " + killed.Trim());
            Check(killed.Trim().Length > 0, "the web view's browser process is found and ended");
            if (!whilePageLoads)
            {
                await Task.Delay(300);
                PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                return;
            }
            var clock = Stopwatch.StartNew();
            async Task<JToken?> Page()
            {
                try { return await c.Call("test.editor.page", new { windowId }); }
                catch (Exception) { return null; }
            }
            var page = await Page();
            while (page?["held"]?.Value<bool>() != true && clock.ElapsedMilliseconds < 20000)
            {
                await Task.Delay(50);
                page = await Page();
            }
            notes.Add($"the new page held {clock.ElapsedMilliseconds} ms after the browser ended: {page?.ToString(Formatting.None)}");
            Check(page?["held"]?.Value<bool>() == true, "a new web view's page asks for its settings (held there)");
            var lost = page!["flushesLost"]!.Value<int>();
            PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
            while ((page?["flushesLost"]?.Value<int>() ?? lost) <= lost && clock.ElapsedMilliseconds < 30000 && IsWindow(handle))
            {
                await Task.Delay(50);
                page = await Page() ?? page;
            }
            notes.Add($"the window closed, its flush lost to the page held: {page?.ToString(Formatting.None)}");
            Check((page?["flushesLost"]?.Value<int>() ?? lost) > lost, "the close's flush goes to the page that cannot answer it yet");
        }
        finally
        {
            // The page let go: it asks for its settings and is in, the close's flush still waiting.
            if (whilePageLoads) try { await c.Call("test.editor.holdPage", new { hold = false }); } catch { }
        }
    }

    // KU04: Keep unsaved changes when closing on, and a page there that does not hand its text over (its answers to a flush
    // dropped, test.editor.dropFlush: busy, or hung): the window still closes without a question, the documents kept with
    // the text the host has - the titled one's edit, reported before, and the untitled one in a tab not shown - and both
    // come back at the next start. It asked about each before (2026-12-24), and a page that does not answer cannot show
    // another tab to be asked about.
    private static async Task KU04(List<string> notes)
    {
        var titled = Fixture("ku04.md", "# KU04\n\nsaved\n");
        string t, u;
        using var host = Process.GetProcessById(hostPid);
        _ = host.Handle;
        using (var c = await Session("e2e KU04 before"))
        {
            t = await Open(c, titled);
            var windowId = await WindowIdOf(c, t);
            await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = true });
            await c.Call("document.replace", new { documentId = t, baseRevision = await Revision(c, t), text = "# KU04\n\nedited, not saved\n" });
            u = (string)(await c.Call("document.create", new { text = "# KU04 untitled\n\nkept though the page did not answer\n", reveal = "document" }))["documentId"]!;
            await Task.Delay(1500);
            await c.Call("document.focus", new { documentId = t });
            await Task.Delay(1500);
            var handle = await WindowOf(windowId, c);
            await c.Call("test.editor.dropFlush", new { drop = true });
            try
            {
                PostMessage(handle, 0x0010, IntPtr.Zero, IntPtr.Zero);
                for (var i = 0; i < 60 && IsWindow(handle); i++) await Task.Delay(250);
                Check(!IsWindow(handle), "the window closes without asking, its page not answering");
            }
            finally
            {
                if (IsWindow(handle)) try { await c.Call("test.editor.dropFlush", new { drop = false }); } catch { }
            }
        }
        Check(host.WaitForExit(20000), "the app exits once its window is closed");
        notes.Add($"exit code 0x{host.ExitCode:x8}");

        using var after = await StartHostAgain(notes, "e2e KU04 after");
        JArray documents = new();
        JToken? kept = null, untitled = null;
        for (var i = 0; i < 60 && (kept == null || untitled == null); i++)
        {
            documents = (JArray)(await after.Call("document.list"))["documents"]!;
            kept = documents.FirstOrDefault(d => string.Equals((string?)d["path"], titled, StringComparison.OrdinalIgnoreCase));
            untitled = documents.FirstOrDefault(d => (string)d["documentId"]! == u);
            if (kept == null || untitled == null) await Task.Delay(250);
        }
        notes.Add("after the start: " + string.Join(", ", documents.Select(d => $"{(string?)d["path"] ?? "untitled"} saved={d["saved"]}")));
        Check(kept != null, "the titled document is open again");
        Check(untitled != null, "the untitled document is open again, with its id");
        var keptId = (string)kept!["documentId"]!;
        async Task<string> TextOf(string id) => ((string)(await Get(after, id))["text"]!).Replace("\r\n", "\n");
        try
        {
            Check(await TextOf(keptId) == "# KU04\n\nedited, not saved\n" && !(bool)kept["saved"]!, "the titled document has its unsaved edit, still unsaved");
            Check(await TextOf(u) == "# KU04 untitled\n\nkept though the page did not answer\n", "the untitled document has its text");
            Check(Disk(titled) == "# KU04\n\nsaved\n", "and the file was never written");
        }
        finally
        {
            var windowId = await WindowIdOf(after, keptId);
            try { await after.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false }); } catch { }
            // Both let go. The untitled one, emptied and then closed as the window's only document, came back "could not
            // be closed": the new empty document meant to take its place was made in its own tab.
            await Discard(after, notes, keptId, u);
        }
    }

    // KU05: Keep unsaved changes when closing off, and the close of KU02 (the web view's browser ended, the window closed
    // while the new page loads): asked about the unsaved untitled document as ever, and nothing lost on the way - the
    // question cancelled, the window stays with both documents and their text, the file not written.
    private static async Task KU05(List<string> notes)
    {
        var titled = Fixture("ku05.md", "# KU05\n\nsaved\n");
        const string untitledText = "# KU05 untitled\n\nasked about, not lost\n";
        using var c = await Session("e2e KU05");
        var t = await Open(c, titled);
        var windowId = await WindowIdOf(c, t);
        await c.Call("test.settings.set", new { windowId, name = "KeepUnsavedOnClose", value = false });
        var u = (string)(await c.Call("document.create", new { text = untitledText, reveal = "document" }))["documentId"]!;
        await Task.Delay(1500);
        await c.Call("document.focus", new { documentId = t });
        await Task.Delay(1500);
        var handle = await WindowOf(windowId, c);
        async Task<string> TextOf(string id) => ((string)(await Get(c, id))["text"]!).Replace("\r\n", "\n");
        try
        {
            await CloseAsTheBrowserEnds(c, windowId, handle, notes, whilePageLoads: true);
            // The question: the first flush waits its 4 s for the page that could not answer it, the untitled tab is shown.
            JToken? asked = null;
            for (var i = 0; i < 60 && asked == null && IsWindow(handle); i++)
            {
                try { asked = await c.Call("test.dialog.press", new { windowId, button = "none" }); }
                catch (Exception) { await Task.Delay(250); }
            }
            notes.Add($"asked: {(string?)asked?["title"]} / {(string?)asked?["content"]}");
            // The question whether to save (Save, Don't save, Cancel), not "could not be shown to be asked about" (one button).
            Check(asked != null && !string.IsNullOrEmpty((string?)asked["secondary"]), "the close asks whether to save the unsaved document");
            await c.Call("test.dialog.press", new { windowId, button = "close" });
            await Task.Delay(1000);
            Check(IsWindow(handle), "the question cancelled, the window stays");
            var documents = (JArray)(await c.Call("document.list"))["documents"]!;
            notes.Add("after: " + string.Join(", ", documents.Select(d => $"{(string?)d["path"] ?? "untitled"} saved={d["saved"]}")));
            var untitled = documents.FirstOrDefault(d => (string)d["documentId"]! == u);
            Check(untitled != null && !(bool)untitled["saved"]!, "the untitled document is still open, unsaved");
            Check(await TextOf(u) == untitledText, "the untitled document has its text");
            Check(await TextOf(t) == "# KU05\n\nsaved\n", "the titled document has its text");
            Check(Disk(titled) == "# KU05\n\nsaved\n", "and the file was not written");
        }
        finally
        {
            try { await c.Call("test.editor.flushWait", new { ms = 0 }); } catch { }
            try { await c.Call("test.dialogs.dismiss"); } catch { }
            await Discard(c, notes, u, t);
        }
    }

    /// <summary>
    /// Answers the app's dialog with its primary button, through UI Automation - the button a person would press.
    /// (A key press does not reach a XAML dialog while keyboard focus is outside the XAML island.) True when a dialog
    /// was answered.
    /// </summary>
    private static string lastDialogProblem = "";

    private static bool AnswerDialog()
    {
        var window = MainWindow();
        if (window == IntPtr.Zero) { lastDialogProblem = "no main window"; return false; }
        try
        {
            var root = System.Windows.Automation.AutomationElement.FromHandle(window);
            var button = Deep.First(root, new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.AutomationIdProperty, "PrimaryButton"));
            if (button == null) { lastDialogProblem = "no PrimaryButton under " + window + ": " + Describe(root, 0); return false; }
            ((System.Windows.Automation.InvokePattern)button.GetCurrentPattern(System.Windows.Automation.InvokePattern.Pattern)).Invoke();
            return true;
        }
        catch (Exception e)
        {
            lastDialogProblem = e.GetType().Name + ": " + e.Message;
            return false;
        }
    }

    /// <summary>A short outline of the UI Automation tree, for a failure message.</summary>
    private static string Describe(System.Windows.Automation.AutomationElement element, int depth)
    {
        if (depth > 6) return "";
        var c = element.Current;
        var text = $"[{c.ControlType.ProgrammaticName.Replace("ControlType.", "")} '{c.Name}' id={c.AutomationId} cls={c.ClassName}";
        var children = element.FindAll(System.Windows.Automation.TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
        foreach (System.Windows.Automation.AutomationElement child in children) text += " " + Describe(child, depth + 1);
        return text + "]";
    }

    /// <summary>
    /// Brings the window to the front. SetForegroundWindow is refused when another process holds the foreground; a
    /// real click on the window's title strip activates it the way a person would.
    /// </summary>
    private static async Task Activate(IntPtr window)
    {
        AllowSetForegroundWindow(hostPid);
        SetForegroundWindow(window);
        for (var i = 0; i < 20 && GetForegroundWindow() != window; i++) await Task.Delay(25);
        if (GetForegroundWindow() == window) return;
        GetWindowRect(window, out var rect);
        SetCursorPos(rect.Left + 120, rect.Top + 12);
        Send(new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0002 } } }, new INPUT { type = 0, u = new InputUnion { mi = new MOUSEINPUT { dwFlags = 0x0004 } } });
        for (var i = 0; i < 40 && GetForegroundWindow() != window; i++) await Task.Delay(25);
    }

    /// <summary>
    /// Another program's window in front at a case's start - a browser open on the PC, given the foreground by Windows when
    /// a case minimized or left the test window (the sentinel, 2026-11-05: JT04, MN02, TH05; VM01, TX01 and CW01 then
    /// failed on keys and clicks that went to it): the test window is taken back to the front first, and what was in front
    /// named. Null when the test host's own window is in front already, or there is none to take back (minimized by a case).
    /// </summary>
    private static async Task<string?> TakeForeground()
    {
        if (hostPid <= 0) return null;
        try
        {
            var front = GetForegroundWindow();
            uint owner = 0;
            if (front != IntPtr.Zero) GetWindowThreadProcessId(front, out owner);
            if (owner == (uint)hostPid) return null;
            var window = MainWindow();
            if (window == IntPtr.Zero || IsIconic(window)) return null;
            var who = "nothing";
            if (front != IntPtr.Zero)
            {
                var title = new StringBuilder(256);
                GetWindowText(front, title, title.Capacity);
                string name;
                try { name = Process.GetProcessById((int)owner).ProcessName; }
                catch (ArgumentException) { name = "process " + owner; }
                who = $"{name} ('{title}')";
            }
            await Activate(window);
            return $"the test window taken back to the front from {who}" + (GetForegroundWindow() == window ? "" : " - it did not come");
        }
        catch (Exception e) { return "the test window not taken to the front: " + e.Message.Split('\n')[0]; }
    }

    // ---- real input ----

    private static IntPtr MainWindow() => Process.GetProcessById(hostPid).MainWindowHandle;

    private static string WindowTitle()
    {
        var sb = new StringBuilder(512);
        GetWindowText(MainWindow(), sb, sb.Capacity);
        return sb.ToString();
    }

    /// <summary>
    /// Real keystrokes into the window that shows the document (not the process's first window: with two windows the
    /// document may be in the other one). The caller waits for them to reach the page (WaitForPage).
    /// </summary>
    private static async Task TypeInto(Client c, string documentId, string text)
    {
        var windowId = (string)(await c.Call("document.focus", new { documentId }))["windowId"]!;
        await TypeIntoWindow(c, windowId, text);
    }

    private static async Task TypeIntoWindow(Client c, string windowId, string text)
    {
        var window = await WindowOf(windowId, c);
        await Activate(window);
        if (GetForegroundWindow() != window) throw new CaseFailed("the test host window could not be brought to the front (is the desktop locked?)");
        // Keyboard focus into the editor as a person gives it: a click in the text area, then Ctrl+End.
        GetWindowRect(window, out var rect);
        // Keyboard focus into the editor page as the app gives it, not by a click: what lies under a click depends on
        // the document (an image block takes the click, and then the keys). Ctrl+End then puts the caret at the end.
        await c.Call("test.editor.focus", new { windowId });
        await Task.Delay(150); // focus hand-over settling; whether the keys arrived is checked by the caller
        Send(Key(0x11, false), Key(0x23, false), Key(0x23, true), Key(0x11, true));
        var inputs = new List<INPUT>();
        foreach (var ch in text)
        {
            inputs.Add(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0004 } } });
            inputs.Add(new INPUT { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wScan = ch, dwFlags = 0x0004 | 0x0002 } } });
        }
        var sent = SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
        if (sent != inputs.Count) throw new CaseFailed($"SendInput sent {sent} of {inputs.Count} events (is the desktop locked?)");
    }

    private static INPUT Key(ushort vk, bool up) => new() { type = 1, u = new InputUnion { ki = new KEYBDINPUT { wVk = vk, dwFlags = up ? 0x0002u : 0u } } };

    private static void Send(params INPUT[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>()) != inputs.Length) throw new CaseFailed("SendInput was refused (is the desktop locked?)");
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanW(char ch);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("user32.dll", EntryPoint = "ClientToScreen")] private static extern bool DmClientToScreen(IntPtr window, ref POINT point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT point);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, System.Text.StringBuilder name, int size);
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsProc callback, IntPtr data);

    // Which window has the keyboard: the foreground window, its thread's focus window with its parents, by class.
    // The window with the keyboard (the web view's, another process's thread): its input language switched to US English,
    // the one it had given back. A case that sends keys one by one (not characters) needs it - a Chinese input method on
    // the test machine took them into its composition.
    private static IntPtr FocusedWindow()
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        var fg = GetForegroundWindow();
        GetGUIThreadInfo(GetWindowThreadProcessId(fg, out _), ref info);
        return info.hwndFocus != IntPtr.Zero ? info.hwndFocus : fg;
    }

    private static IntPtr UseEnglishKeyboard()
    {
        var target = FocusedWindow();
        var was = GetKeyboardLayout(GetWindowThreadProcessId(target, out _));
        PostMessage(target, 0x0050, IntPtr.Zero, LoadKeyboardLayout("00000409", 0));
        return was;
    }

    private static void UseKeyboard(IntPtr layout) => PostMessage(FocusedWindow(), 0x0050, IntPtr.Zero, layout);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadKeyboardLayout(string id, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);

    private static string FocusInfo(IntPtr window)
    {
        var info = new GUITHREADINFO { cbSize = Marshal.SizeOf<GUITHREADINFO>() };
        var fg = GetForegroundWindow();
        GetGUIThreadInfo(GetWindowThreadProcessId(fg, out _), ref info);
        string Name(IntPtr h) { var n = new System.Text.StringBuilder(256); GetClassName(h, n, 256); return n.Length > 0 ? n.ToString() : "-"; }
        var chain = new List<string>();
        for (var h = info.hwndFocus; h != IntPtr.Zero && chain.Count < 6; h = GetParent(h)) chain.Add(Name(h));
        return $"foreground {(fg == window ? "the test window" : Name(fg))}, focus {string.Join(" < ", chain)}";
    }

    [StructLayout(LayoutKind.Sequential)] private struct GUITHREADINFO { public int cbSize; public uint flags; public IntPtr hwndActive, hwndFocus, hwndCapture, hwndMenuOwner, hwndMoveSize, hwndCaret; public RECT rcCaret; }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GUITHREADINFO info);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);

    /// <summary>Waits until the page itself holds text satisfying the condition (test.editor.pageText), bounded.</summary>
    private static async Task<string> WaitForPage(Client c, string documentId, Func<string, bool> condition, string what)
    {
        string? text = null;
        for (var i = 0; i < 100; i++)
        {
            text = (string?)(await c.Call("test.editor.pageText", new { documentId }))["text"];
            if (text != null && condition(text)) return text;
            await Task.Delay(50);
        }
        throw new CaseFailed($"{what} never reached the page ({JsonConvert.SerializeObject(text)}); screen: {Screenshot("no-keystroke-" + DateTime.Now.ToString("HHmmss"))}");
    }

    [StructLayout(LayoutKind.Sequential)] private struct INPUT { public uint type; public InputUnion u; }
    [StructLayout(LayoutKind.Explicit)] private struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public MOUSEINPUT mi; }
    [StructLayout(LayoutKind.Sequential)] private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, INPUT[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
}
