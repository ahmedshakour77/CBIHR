using System.Diagnostics;

namespace API.HR.Node.Security;

/// <summary>
/// P0-07 (SEC-HTTP-05): what an API may tell a client about a failure.
/// Messages from domain / validation exceptions (written for users, e.g. Excel import
/// rule violations) pass through; anything from the database, the runtime or a library
/// (SQL text, schema names, stack details) is replaced by a generic message with a
/// trace id that support can match against the server log.
/// </summary>
public static class SafeErrorMessage
{
    public static string For(Exception exception)
    {
        if (IsUserFacing(exception))
        {
            return exception.Message;
        }

        var traceId = Activity.Current?.TraceId.ToString() ?? "n/a";
        return $"حدث خطأ غير متوقع أثناء معالجة الطلب. رقم التتبع: {traceId}";
    }

    internal static bool IsUserFacing(Exception exception) =>
        exception is API.HR.Node.Services.Security.DocumentImageRejectedException
            or KeyNotFoundException
            or FormatException
            or ArgumentException
        || (exception is InvalidOperationException && exception.InnerException is null
            && exception.GetType() == typeof(InvalidOperationException)
            && !(exception.Source?.StartsWith("Microsoft.", StringComparison.Ordinal) ?? false)
            && !(exception.Source?.StartsWith("System.", StringComparison.Ordinal) ?? false));
}
