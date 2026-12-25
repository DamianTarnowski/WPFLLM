using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;

namespace WPFLLM.Tests.Integration;

[TestClass]
public sealed class TitleWorkflowTests
{
    private TestDatabaseService _db = null!;
    private Conversation _thread = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _db = new();
        await _db.InitializeAsync();
        _thread = await _db.CreateConversationAsync("Untitled");
    }

    [TestCleanup]
    public void Cleanup() => _db.Dispose();

    [TestMethod]
    public async Task SuggestDoesNotRenameUntilAppliedAndUndoSurvivesReopening()
    {
        var id = _thread.Id;
        var proposal = await _db.ProposeTitleAsync(id, _thread.Title, "Library hours", AiAutomationMode.Suggest);
        Assert.IsTrue(proposal is TitleChange { CanApply: true });
        Assert.AreEqual("Untitled", (await _db.GetConversationsAsync()).Single().Title);
        var proposed = (await _db.GetLastTitleChangeAsync(id))!;
        var applied = await _db.DecideTitleAsync(id, proposed.Id, TitleChoice.Apply);
        Assert.IsTrue(applied is TitleChange { CanUndo: true });
        Assert.AreEqual("Library hours", (await _db.GetConversationsAsync()).Single().Title);
        await _db.InitializeAsync();
        var last = (await _db.GetLastTitleChangeAsync(id))!;
        Assert.IsTrue(await _db.DecideTitleAsync(id, proposed.Id, TitleChoice.Apply) is TitleRefusal);
        Assert.IsTrue(await _db.DecideTitleAsync(id, last.Id, TitleChoice.Undo) is TitleChange { Step: TitleStep.Undone });
        Assert.AreEqual("Untitled", (await _db.GetConversationsAsync()).Single().Title);
        Assert.AreEqual(3L, await AuditCountAsync());
        await _db.DeleteConversationAsync(id);
        Assert.AreEqual(0L, await AuditCountAsync());
    }

    [TestMethod]
    public async Task TitleHistoryKeepsItsUtcInstantAcrossDisplayCultures()
    {
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            var result = await _db.ProposeTitleAsync(_thread.Id, _thread.Title, "Hours", AiAutomationMode.AutoExecute);
            if (result is not TitleChange applied) { Assert.Fail("Title update failed."); return; }
            foreach (var name in new[] { "ar-SA", "th-TH", "pl-PL" })
            {
                System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(name);
                var previous = await _db.GetLastTitleChangeAsync(_thread.Id);
                Assert.AreEqual(applied.CreatedAt, previous!.CreatedAt);
                Assert.AreEqual(applied.Current, (await _db.GetConversationsAsync()).Single().Title);
            }
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
    }

    [TestMethod]
    public async Task AutoExecuteChangesTheTitleAndHasOneUndo()
    {
        var id = _thread.Id;
        var applied = await _db.ProposeTitleAsync(id, _thread.Title, "Visiting hours", AiAutomationMode.AutoExecute);
        Assert.IsTrue(applied is TitleChange { CanUndo: true, Mode: AiAutomationMode.AutoExecute });
        Assert.AreEqual("Visiting hours", (await _db.GetConversationsAsync()).Single().Title);
        var last = (await _db.GetLastTitleChangeAsync(id))!;
        Assert.IsTrue(await _db.DecideTitleAsync(id, last.Id, TitleChoice.Undo) is TitleChange);
        Assert.IsTrue(await _db.DecideTitleAsync(id, last.Id, TitleChoice.Undo) is TitleRefusal);
        Assert.AreEqual(2L, await AuditCountAsync());
    }

    [TestMethod]
    public async Task AManualRenameOrNewerDecisionWinsOverALateAction()
    {
        var id = _thread.Id;
        await _db.ProposeTitleAsync(id, _thread.Title, "Gate", AiAutomationMode.Suggest);
        var last = (await _db.GetLastTitleChangeAsync(id))!;
        _thread.Title = "My title";
        await _db.UpdateConversationAsync(_thread);
        Assert.IsTrue(await _db.DecideTitleAsync(id, last.Id, TitleChoice.Apply) is TitleRefusal);
        Assert.IsTrue(await _db.ProposeTitleAsync(id, "Untitled", "Late", AiAutomationMode.AutoExecute) is TitleRefusal);
        Assert.AreEqual("My title", (await _db.GetConversationsAsync()).Single().Title);
    }

    [TestMethod]
    public async Task DismissAndWrongConversationLeaveBothTitlesUntouched()
    {
        var other = await _db.CreateConversationAsync("Other");
        await _db.ProposeTitleAsync(_thread.Id, _thread.Title, "Schedule", AiAutomationMode.Suggest);
        var last = (await _db.GetLastTitleChangeAsync(_thread.Id))!;
        Assert.IsTrue(await _db.DecideTitleAsync(other.Id, last.Id, TitleChoice.Apply) is TitleRefusal);
        Assert.IsTrue(await _db.DecideTitleAsync(_thread.Id, last.Id, TitleChoice.Dismiss) is TitleChange { Step: TitleStep.Dismissed });
        Assert.IsTrue(await _db.DecideTitleAsync(_thread.Id, last.Id, TitleChoice.Apply) is TitleRefusal);
        CollectionAssert.AreEquivalent(new[] { "Untitled", "Other" }, (await _db.GetConversationsAsync()).Select(c => c.Title).ToArray());
    }

    [TestMethod]
    public async Task AStaleIndexingTaskCannotReattachAnEmbeddingAfterAnEdit()
    {
        var msg = await _db.AddMessageAsync(_thread.Id, "user", "Before");
        msg.Content = "After";
        await _db.UpdateMessageAsync(msg);
        await _db.UpdateMessageEmbeddingAsync(msg.Id, "legacy", "Before");
        Assert.AreEqual(0, (await _db.GetAllMessagesWithEmbeddingsAsync()).Count);
    }

    private async Task<long> AuditCountAsync()
    {
        using var conn = new SqliteConnection("Data Source=" + _db.DatabasePath + ";Pooling=False");
        await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM TitleLog";
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
