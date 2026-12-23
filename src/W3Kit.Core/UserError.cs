namespace W3Kit;

/// <summary>Ошибка, которую может исправить вызывающий: код, что не так, что подставить вместо.</summary>
public sealed class UserError(string code, string message, params string[] suggest) : Exception(message)
{
    public string Code { get; } = code; public string[] Suggest { get; } = suggest;
}
