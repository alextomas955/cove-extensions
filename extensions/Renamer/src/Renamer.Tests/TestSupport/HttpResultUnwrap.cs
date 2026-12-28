using Microsoft.AspNetCore.Http;

namespace Renamer.Tests.TestSupport;

/// <summary>
/// A <c>Results&lt;…&gt;</c> union implements neither <see cref="IStatusCodeHttpResult"/> nor
/// <see cref="IValueHttpResult"/>, so a status or a value must be read from the result inside it.
/// </summary>
internal static class HttpResultUnwrap
{
    public static IResult Unwrap(IResult result)
        => result is INestedHttpResult nested ? nested.Result : result;

    public static int StatusOf(IResult result)
        => Assert.IsType<IStatusCodeHttpResult>(Unwrap(result), exactMatch: false).StatusCode ?? 0;

    /// <summary>The body, which must be a <typeparamref name="T"/>. A refusal carries a value too.</summary>
    public static T ValueOf<T>(IResult result)
        => Assert.IsType<T>(Assert.IsType<IValueHttpResult>(Unwrap(result), exactMatch: false).Value);
}
