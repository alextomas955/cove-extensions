using System.Diagnostics;
using Cove.Extensions.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using WhisparrSync.Connection;
using WhisparrSync.Contracts;
using WhisparrSync.Refusals;

namespace WhisparrSync.Setup;

internal static class SetupGate
{
    internal const string ProblemCode = "SETUP_INCOMPLETE";

    internal const string UnreachableCode = "WHISPARR_UNREACHABLE";

    internal const string TooOldCode = "WHISPARR_TOO_OLD";

    internal const string ConnectionChangedCode = "CONNECTION_CHANGED";

    /// <summary>
    /// Refuses with a <c>409</c> unless every setup check passed. Cove enforces the permission
    /// before this filter runs.
    /// </summary>
    internal static RouteHandlerBuilder RequiresSetup(this RouteHandlerBuilder route)
        => route.Gated(view => view.Ready ? null : FirstFailing(view));

    /// <summary>
    /// Refuses with a <c>409</c> unless the connection check passed. For the callback registration,
    /// which is how the callback check is made to pass.
    /// </summary>
    internal static RouteHandlerBuilder RequiresConnection(this RouteHandlerBuilder route)
        => route.Gated(view => view.Items.FirstOrDefault(
            item => item.Kind is SetupCheckKind.Connection
                && item.State is SetupCheckState.Failed));

    /// <summary>
    /// Drops the held reading once the route has ended. For a route that writes a setting one of
    /// the checks reads. A request that is cancelled or fails can have written it already.
    /// </summary>
    internal static RouteHandlerBuilder DropsSetupReading(this RouteHandlerBuilder route)
        => route.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context).ConfigureAwait(false);
            }
            finally
            {
                context.HttpContext.RequestServices.GetRequiredService<SetupReadingHold>().Drop();
            }
        });

    internal const string NothingChangedSentence = "Nothing was changed.";

    /// <summary>
    /// Why a refused request or run did nothing, naming the first failing check. The caller states
    /// first what was not done. A Whisparr that gave no answer is stated as that, because no
    /// setting has to change.
    /// </summary>
    internal static string IncompleteSentence(SetupCheckView view)
    {
        if (SetupReadingHold.UnreachableIn(view))
        {
            return RunRefusal.SentenceFor(RefusalKind.DidNotReachWhisparr);
        }

        if (SetupReadingHold.TooOldIn(view))
        {
            return RunRefusal.SentenceFor(RefusalKind.WhisparrTooOld);
        }

        var failing = FirstFailing(view);
        if (failing is { Kind: SetupCheckKind.Connection, Reason: SetupFailureReason.KeyRejected })
        {
            return "Whisparr refused the API key. Copy the key from Whisparr's Settings → General into "
                + "Settings → Extensions → Whisparr Sync.";
        }

        return "Whisparr Sync setup is not finished. "
            + (failing is not null
                ? "The " + Named(failing.Kind) + " check failed. "
                : string.Empty)
            + "Finish the setup in Settings → Extensions → Whisparr Sync.";
    }

    // The settings page makes the connection its first step and the webhook its second, so the
    // refusal names the check of the step the user is on.
    private static SetupCheckItem? FirstFailing(SetupCheckView view)
        => view.Items
            .Where(item => item.State is SetupCheckState.Failed)
            .OrderBy(item => item.Kind switch
            {
                SetupCheckKind.Connection => 0,
                SetupCheckKind.Callback => 1,
                SetupCheckKind.MetadataSource
                    or SetupCheckKind.MetadataServer
                    or SetupCheckKind.RootFolders
                    or SetupCheckKind.Renaming
                    or SetupCheckKind.HardLinks
                    or SetupCheckKind.LibraryWritable
                    or SetupCheckKind.MonitorNewItems
                    or SetupCheckKind.TitleSearch => 2,
                _ => throw new UnreachableException(),
            })
            .FirstOrDefault();

    private static RouteHandlerBuilder Gated(
        this RouteHandlerBuilder route, Func<SetupCheckView, SetupCheckItem?> refusing)
        => route
            .AddEndpointFilter(async (context, next) =>
            {
                var services = context.HttpContext.RequestServices;
                var reading = await services.GetRequiredService<SetupReadingHold>()
                    .ReadAsync(context.HttpContext.RequestAborted)
                    .ConfigureAwait(false);

                if (refusing(reading.View) is not null)
                {
                    return new ConflictProblem(
                        CodeOf(reading.View),
                        NothingChangedSentence + " " + IncompleteSentence(reading.View));
                }

                services.GetRequiredService<WhisparrTargets>().CheckedAt(reading.Address);
                try
                {
                    return await next(context).ConfigureAwait(false);
                }
                catch (ConnectionChangedException changed)
                {
                    return new ConflictProblem(ConnectionChangedCode, changed.Message);
                }
            })
            .Produces<ExtensionProblemDetails>(StatusCodes.Status409Conflict, Problems.MediaType);

    private static string CodeOf(SetupCheckView view)
    {
        if (SetupReadingHold.UnreachableIn(view))
        {
            return UnreachableCode;
        }

        return SetupReadingHold.TooOldIn(view) ? TooOldCode : ProblemCode;
    }

    // The names the settings checklist shows on each check's row.
    private static string Named(SetupCheckKind kind)
        => kind switch
        {
            SetupCheckKind.Connection => "Whisparr connection",
            SetupCheckKind.MetadataSource => "Metadata source",
            SetupCheckKind.RootFolders => "Root folder",
            SetupCheckKind.Renaming => "File renaming",
            SetupCheckKind.HardLinks => "Hard links",
            SetupCheckKind.LibraryWritable => "Library write access",
            SetupCheckKind.Callback => "Import webhook",
            SetupCheckKind.MetadataServer or SetupCheckKind.MonitorNewItems or SetupCheckKind.TitleSearch
                => throw new ArgumentException($"{kind} warns and never fails.", nameof(kind)),
            _ => throw new UnreachableException(),
        };
}
