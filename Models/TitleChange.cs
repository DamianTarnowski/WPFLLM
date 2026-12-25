namespace WPFLLM.Models;

public enum AiAutomationMode { Suggest, AutoExecute }
public enum TitleStep { Suggested, Applied, Dismissed, Undone, Manual }
public enum TitleChoice { Apply, Dismiss, Undo }

public sealed record TitleChange(long Id, long ConversationId, string Previous, string Proposed,
    AiAutomationMode Mode, TitleStep Step, DateTimeOffset CreatedAt)
{
    public bool CanApply => Step == TitleStep.Suggested;
    public bool CanUndo => Step == TitleStep.Applied;
    public string Current => CanUndo || Step == TitleStep.Manual ? Proposed : Previous;
}

public sealed record TitleRefusal(string Reason);
public union TitleResult(TitleChange, TitleRefusal);
