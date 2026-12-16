using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Typedown.Core.Services;

namespace Typedown.ReliabilityTests;

/// <summary>
/// An export's file is the one the window chose, never one the page names (the audit of 2026-12-07, A3: the page's
/// answer carried the path, and the host wrote the page's content to it - any script in the page could write any
/// file). The page holds a ticket; these are the answers a page can give and what each gets.
/// </summary>
[TestClass]
public class PendingExportsTests
{
    [TestMethod]
    public void A_ticket_gives_the_file_the_window_chose_once()
    {
        var pending = new PendingExports();
        var ticket = pending.Add(3, @"C:\Users\me\Documents\out.html");
        var export = pending.Take(ticket);
        Assert.IsNotNull(export);
        Assert.AreEqual(3, export.ConfigId);
        Assert.AreEqual(@"C:\Users\me\Documents\out.html", export.FilePath);
        Assert.IsFalse(export.IsPrint);
        // The same answer again (a page that keeps the ticket to write the file a second time, with other content).
        Assert.IsNull(pending.Take(ticket));
        Assert.AreEqual(0, pending.Count);
    }

    [TestMethod]
    public void An_answer_with_no_ticket_or_one_never_given_gets_nothing()
    {
        var pending = new PendingExports();
        // No export asked for at all: what the audit's page did.
        Assert.IsNull(pending.Take(null));
        Assert.IsNull(pending.Take(""));
        Assert.IsNull(pending.Take(@"C:\Users\me\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup\x.bat"));
        var ticket = pending.Add(1, @"C:\out.html");
        foreach (var guess in new[] { ticket.ToLowerInvariant(), ticket + "0", ticket[1..], " " + ticket, new string('0', ticket.Length), "1", "0" })
            if (guess != ticket) Assert.IsNull(pending.Take(guess), guess);
        // The guesses took nothing away: the real answer still finds its export.
        Assert.AreEqual(@"C:\out.html", pending.Take(ticket)?.FilePath);
    }

    [TestMethod]
    public void Tickets_are_long_random_and_each_exports_own()
    {
        var pending = new PendingExports();
        var tickets = new HashSet<string>();
        for (var i = 0; i < 2000; i++)
        {
            var ticket = pending.Add(i, $@"C:\out{i}.html");
            Assert.AreEqual(32, ticket.Length);
            Assert.IsTrue(ticket.All(Uri.IsHexDigit));
            Assert.IsTrue(tickets.Add(ticket), "a ticket given twice");
        }
        // Two exports waiting at once: each answer writes its own file.
        var a = pending.Add(1, @"C:\a.html");
        var b = pending.Add(2, @"C:\b.pdf");
        Assert.AreEqual(@"C:\b.pdf", pending.Take(b)?.FilePath);
        Assert.AreEqual(@"C:\a.html", pending.Take(a)?.FilePath);
    }

    [TestMethod]
    public void Exports_never_answered_do_not_pile_up()
    {
        var pending = new PendingExports();
        var first = pending.Add(1, @"C:\first.html");
        for (var i = 0; i < PendingExports.Limit; i++) pending.Add(1, $@"C:\later{i}.html");
        Assert.AreEqual(PendingExports.Limit, pending.Count);
        Assert.IsNull(pending.Take(first), "the oldest export went when the limit was passed");
    }

    [TestMethod]
    public void A_print_has_no_file_and_an_export_must_have_one()
    {
        var pending = new PendingExports();
        var print = pending.Take(pending.AddPrint());
        Assert.IsNotNull(print);
        Assert.IsTrue(print.IsPrint);
        Assert.IsNull(print.FilePath);
        Assert.ThrowsException<ArgumentException>(() => pending.Add(1, null));
        Assert.ThrowsException<ArgumentException>(() => pending.Add(1, ""));
    }
}
