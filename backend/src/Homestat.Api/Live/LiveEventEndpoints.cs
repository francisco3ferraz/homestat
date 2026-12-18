using System.Net.ServerSentEvents;
using Microsoft.AspNetCore.Http.Features;

namespace Homestat.Api.Live;

public static class LiveEventEndpoints
{
    public static IEndpointRouteBuilder MapLiveEventEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/events", async (HttpContext http, LiveEvents events, IHostApplicationLifetime lifetime) =>
            {
                // Open streams would otherwise hold up shutdown until they time out.
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted, lifetime.ApplicationStopping);
                http.Response.ContentType = "text/event-stream";
                http.Response.Headers.CacheControl = "no-cache";
                http.Features.GetRequiredFeature<IHttpResponseBodyFeature>().DisableBuffering();
                // Sends the headers now, so the client knows it is connected before the first event.
                await http.Response.Body.FlushAsync(stop.Token);
                try
                {
                    await SseFormatter.WriteAsync(events.SubscribeAsync(http.Request.Headers["Last-Event-ID"], stop.Token), http.Response.Body, stop.Token);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                }
            })
            .WithTags("Events")
            .WithName("StreamEvents")
            .WithSummary("""
                One server-sent event stream with every change in the home. Each event has an ID; reconnecting with
                Last-Event-ID replays the events missed since, or sends "resync" when they can't be replayed.
                Event types: readings-received (Reading[], never held ones), room-created and room-changed (Room), room-deleted
                ({ id }; its Devices each get a device-changed, its subscribers a person-changed), person-created and person-changed
                (Person), person-deleted ({ id }; their Notifications stay in the log, with no personId), notification-queued and notification-changed (Notification), device-discovered, device-changed, device-online
                and device-offline (Device; a new Current Release sends a device-changed for each Device that becomes Outdated or no longer is), device-forgotten ({ id }; its Metric Conflicts go with it), metric-defined and
                metric-changed (Metric), metric-conflict-raised and metric-conflict-resolved (MetricConflict), alert-pending, alert-fired, alert-resolved and
                alert-cancelled (Alert; a cancelled Alert leaves the Alert log), alert-rule-created and
                alert-rule-changed (AlertRule), alert-rule-deleted ({ id }; also for a forgotten Device's Device Rules),
                system-status-changed (SystemStatus, whenever any of its fields changes), firmware-release-uploaded and
                firmware-release-changed (FirmwareRelease; a change to its Rollout or to whether it is the Current Release), resync.
                """)
            .Produces<string>(StatusCodes.Status200OK, "text/event-stream");

        return app;
    }
}
