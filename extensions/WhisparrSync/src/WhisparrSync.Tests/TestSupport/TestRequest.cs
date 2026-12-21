using Microsoft.AspNetCore.Http;

namespace WhisparrSync.Tests.TestSupport;

internal static class TestRequest
{
    public static DefaultHttpContext From(string origin, int localPort = 0)
    {
        var at = new Uri(origin);
        var http = new DefaultHttpContext();
        http.Request.Scheme = at.Scheme;
        http.Request.Host = new HostString(at.Authority);
        http.Connection.LocalPort = localPort;
        return http;
    }
}
