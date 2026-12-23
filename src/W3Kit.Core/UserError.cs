namespace W3Kit;

/// <summary>An error the caller can fix: a code, what is wrong, what to use instead.</summary>
public sealed class UserError(string code, string message, params string[] suggest) : Exception(message)
{
    public string Code { get; } = code; public string[] Suggest { get; } = suggest;
    /// <summary>Number of the operation in the batch, from zero.</summary>
    public int? Op { get; set; }
}
