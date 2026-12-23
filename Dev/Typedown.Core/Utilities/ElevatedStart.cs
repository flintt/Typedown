using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Typedown.Core.Utilities
{
    /// <summary>
    /// A start as administrator, and what is done about it. Windows gives an elevated WinUI 3 window no drag and drop at
    /// all: the side bar's files and the outline's rows could not be dragged, clicks now and then went unanswered (a reader's PC,
    /// 2026-12-21: a .md double-clicked in a search tool that ran as administrator started the app elevated; started
    /// again normally, everything worked).
    ///
    /// A start that only opens files, elevated by the program that asked for it while Windows' own shell is not, is
    /// handed to the shell to open those files again (App/ElevatedLaunch: Explorer's ShellExecute, which starts the app
    /// unelevated) and this process ends before a window shows. Any other elevated start says so in a notice once the
    /// window shows, with what to do about it.
    ///
    /// Plain .NET: the decisions here are unit-tested on Linux (Tests/Typedown.ReliabilityTests); the facts are read on
    /// Windows (Dev/Typedown/Utilities/ElevatedLaunch.cs).
    /// </summary>
    public static class ElevatedStart
    {
        /// <summary>TOKEN_ELEVATION_TYPE: Default (no split token), Full (the elevated half), Limited (the filtered half).</summary>
        public const int TypeDefault = 1, TypeFull = 2, TypeLimited = 3;

        /// <summary>
        /// The process token's elevation and its type, HKLM\...\Policies\System EnableLUA (missing: 1, Windows' default)
        /// and whether the account is the built-in Administrator; null where not read.
        /// </summary>
        public readonly record struct Token(bool? Elevated, int? Type, int? EnableLua, bool BuiltInAdministrator);

        /// <summary>A file the start carries, and whether this app is what Windows opens it with (null: not known).</summary>
        public readonly record struct OpenedFile(string Path, bool? OwnHandler);

        /// <summary>
        /// What a start knows when it is to decide: its token, the files it was asked to open, whether the shell
        /// (Explorer, the desktop's process) is elevated (null: not known), whether this start handed over already,
        /// and whether it is the automation test host (which never hands over).
        /// </summary>
        public sealed record Facts(Token Token, IReadOnlyList<OpenedFile> Files, bool? ShellElevated, bool HandedOverBefore = false, bool TestHost = false);

        public enum Choice
        {
            /// <summary>Not elevated: nothing to do.</summary>
            None,
            /// <summary>The files given to the shell to open, unelevated; this process ends.</summary>
            HandOver,
            /// <summary>Started as usual, the window saying it runs as administrator.</summary>
            Notice,
        }

        /// <summary>What the notice says to do.</summary>
        public enum Reason
        {
            /// <summary>Started as administrator (a split token's elevated half): start it normally.</summary>
            Started,
            /// <summary>
            /// Everything runs as administrator: User Account Control off, turned on and the PC not restarted since, or the
            /// built-in Administrator. Starting it normally does not help.
            /// </summary>
            System,
        }

        /// <summary>Elevated, by the token (an unread token is not taken for elevated: nothing is done then).</summary>
        public static bool IsElevated(Token token) => token.Elevated == true;

        /// <summary>
        /// A split token's elevated half with User Account Control on: an unelevated start of the same user is possible.
        /// Not with User Account Control off or the built-in Administrator (their token is Default), nor not known.
        /// </summary>
        public static bool CanStartUnelevated(Token token) =>
            token.Elevated == true && token.Type == TypeFull && token.EnableLua != 0 && !token.BuiltInAdministrator;

        /// <summary>
        /// Whether the automation endpoint may listen (the audit of 2026-12-23, L11): not in a split token's elevated half
        /// (User Account Control on) - the pipe's ACL names the user, so every unelevated program of the user could have
        /// opened and saved, through this process, files only administrators may write. With everything elevated (User
        /// Account Control off, the built-in Administrator) there is no lower program to fear; the test host is always
        /// driven.
        /// </summary>
        public static bool AutomationMayListen(Token token, bool testHost) => testHost || !CanStartUnelevated(token);

        /// <summary>
        /// Settings says, beside the automation switch, that automation is not available (the user, 2026-12-23: L11 had no
        /// word in the interface, the switch on and nothing listening): for this token, outside the test host - the test
        /// host's endpoint listens whatever its token, but its simulated one (test.elevated.notice) shows the hint.
        /// </summary>
        public static bool AutomationWithheldFor(Token token) => !AutomationMayListen(token, testHost: false);

        /// <summary>Whether this process withholds automation for its elevation (the app sets it: the token is read there).</summary>
        public static Func<bool> AutomationWithheld { get; set; } = () => false;

        public static Choice Decide(Facts facts)
        {
            if (facts == null || !IsElevated(facts.Token)) return Choice.None;
            if (CanHandOver(facts)) return Choice.HandOver;
            return Choice.Notice;
        }

        /// <summary>
        /// Every condition for the hand-over: a split elevated token, files to open and nothing else, each one opened by
        /// this app by default (the shell would open it with that), the shell itself not elevated (or it would start the
        /// app elevated again), not done already in this start, not the test host.
        /// </summary>
        public static bool CanHandOver(Facts facts) =>
            facts != null
            && CanStartUnelevated(facts.Token)
            && !facts.HandedOverBefore
            && !facts.TestHost
            && facts.ShellElevated == false
            && facts.Files is { Count: > 0 }
            && facts.Files.All(f => !string.IsNullOrEmpty(f.Path) && f.OwnHandler == true);

        /// <summary>Why the condition for a hand-over was not met, for the log ("" when it is).</summary>
        public static string WhyNot(Facts facts)
        {
            if (facts == null) return "no facts";
            if (!IsElevated(facts.Token)) return "not elevated";
            if (!CanStartUnelevated(facts.Token)) return "no unelevated start possible (" + Describe(facts.Token) + ")";
            if (facts.HandedOverBefore) return "handed over already";
            if (facts.TestHost) return "the test host";
            if (facts.Files is not { Count: > 0 }) return "no files to open";
            if (facts.ShellElevated != false) return facts.ShellElevated == true ? "the shell is elevated too" : "the shell's elevation not known";
            foreach (var f in facts.Files)
            {
                if (string.IsNullOrEmpty(f.Path)) return "a file without a path";
                if (f.OwnHandler != true) return (f.OwnHandler == false ? "another program opens " : "not known what opens ") + Path.GetExtension(f.Path) + " files";
            }
            return "";
        }

        public static Reason ReasonOf(Token token) => CanStartUnelevated(token) ? Reason.Started : Reason.System;

        /// <summary>The common text (Resources) that says what to do, after ElevatedNotice.Running.</summary>
        public static string ReasonKey(Reason reason) => reason == Reason.Started ? "ElevatedNotice.Started" : "ElevatedNotice.System";

        /// <summary>
        /// The files a start carries, from its command line (the program's own path first, the test host's arguments
        /// taken off): the first argument after the program's path, as a full path (the only file a start opens), when each one names a file there is; null when any
        /// is something else (a switch, a folder, a file gone) - such a start is not handed over.
        /// </summary>
        public static IReadOnlyList<string> FilesOf(string[] commandLine, Func<string, bool> fileExists)
        {
            if (commandLine == null || commandLine.Length < 2) return Array.Empty<string>();
            var files = new List<string>();
            foreach (var arg in commandLine.Skip(1))
            {
                if (string.IsNullOrWhiteSpace(arg) || arg.StartsWith("-")) return null;
                string full;
                try { full = Path.GetFullPath(arg); }
                catch { return null; }
                if (!fileExists(full)) return null;
                files.Add(full);
            }
            // The first only: a start opens the first file it is given (the others are not opened), and one file handed
            // over cannot half succeed - several, a failure after the first opened that one twice.
            return files.Count > 1 ? files.Take(1).ToList() : files;
        }

        /// <summary>
        /// Whether this app is what Windows opens a file type with: the association's AppUserModelId (a packaged app's,
        /// AssocQueryString ASSOCSTR_APPID) the app's own, or the association's program (ASSOCSTR_EXECUTABLE) the app's own
        /// exe. Null when neither could be read; false when one was and is another's.
        /// </summary>
        public static bool? IsOwnHandler(string assocAppId, string assocExecutable, string ownAppId, string ownExecutable)
        {
            if (!string.IsNullOrEmpty(ownAppId) && !string.IsNullOrEmpty(assocAppId)
                && string.Equals(assocAppId.Trim(), ownAppId.Trim(), StringComparison.OrdinalIgnoreCase))
                return true;
            if (!string.IsNullOrEmpty(ownExecutable) && !string.IsNullOrEmpty(assocExecutable) && SamePath(assocExecutable, ownExecutable))
                return true;
            if (string.IsNullOrEmpty(assocAppId) && string.IsNullOrEmpty(assocExecutable)) return null;
            return false;
        }

        private static bool SamePath(string a, string b)
        {
            static string Norm(string p)
            {
                p = p.Trim().Trim('"');
                try { p = Path.GetFullPath(p); } catch { }
                return p.TrimEnd('\\', '/');
            }
            return string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The token for the log: "token full, elevated, EnableLUA 1".</summary>
        public static string Describe(Token token) =>
            "token " + token.Type switch { TypeDefault => "default", TypeFull => "full", TypeLimited => "limited", null => "unread", var t => t.ToString() }
            + ", " + token.Elevated switch { true => "elevated", false => "not elevated", null => "elevation unread" }
            + ", EnableLUA " + (token.EnableLua?.ToString() ?? "unread")
            + (token.BuiltInAdministrator ? ", the built-in Administrator" : "");

        /// <summary>
        /// The test host's elevated start (test.elevated.notice): "full" (started as administrator), "uac-off",
        /// "not-restarted" (UAC turned on, the PC not restarted since), "builtin"; anything else not elevated.
        /// </summary>
        public static Token FromTestName(string value) => value switch
        {
            "full" or "true" => new Token(true, TypeFull, 1, false),
            "uac-off" => new Token(true, TypeDefault, 0, false),
            "not-restarted" => new Token(true, TypeDefault, 1, false),
            "builtin" => new Token(true, TypeDefault, 1, true),
            _ => new Token(false, TypeDefault, 1, false),
        };
    }
}
