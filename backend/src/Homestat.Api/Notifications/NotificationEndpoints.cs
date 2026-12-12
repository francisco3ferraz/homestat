using Homestat.Api.Persons;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Notifications;

public static class NotificationEndpoints
{
    private const int MaxListed = 1000;

    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/notifications", async Task<Results<Ok<IReadOnlyList<Notification>>, ValidationProblem>> (
                NotificationQueue queue, Guid? personId, string? status, Guid? alertId, string? deviceId, int limit = 200) =>
            {
                // Bound by hand: a query string enum only binds by its C# name, not the name the JSON uses.
                NotificationStatus? only = null;
                if (status is not null)
                {
                    if (!Enum.TryParse<NotificationStatus>(status, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
                        return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["Give queued, retrying, sent or failed."] });
                    only = parsed;
                }
                if (limit is < 1 or > MaxListed)
                    return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["limit"] = [$"List between 1 and {MaxListed} Notifications."] });
                return TypedResults.Ok(await queue.ListAsync(personId, only, alertId, deviceId, limit));
            })
            .WithTags("Notifications")
            .WithName("ListNotifications")
            .WithSummary("""
                The Notification log, newest first: 'limit' of them (200 by default), only one Person's, only one Alert's, only those telling
                the Admins that one Device went offline or came back, or only those with one status (queued, retrying, sent or failed), if asked.
                """);

        app.MapPost("/api/persons/{id:guid}/test-notification", async Task<Results<Accepted<Notification>, NotFound>> (
                Guid id, PersonRegistry persons, NotificationQueue queue) =>
            {
                if (await persons.GetAsync(id) is not { } person)
                    return TypedResults.NotFound();
                var text = $"Homestat test: {person.Name}, you're set up to get notifications from Homestat on WhatsApp.";
                return TypedResults.Accepted("/api/notifications", await queue.EnqueueAsync(person.Id, person.Name, NotificationSubject.Test, text));
            })
            .WithTags("Persons")
            .WithName("SendTestNotification")
            .WithSummary("Queues a test Notification to a Person, to check their CallMeBot opt-in works. Its delivery shows in the Notification log.");

        return app;
    }
}
