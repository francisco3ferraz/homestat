using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Alerts;

public static class AlertRuleEndpoints
{
    public static IEndpointRouteBuilder MapAlertRuleEndpoints(this IEndpointRouteBuilder app)
    {
        var rules = app.MapGroup("/api/alert-rules").WithTags("Alert Rules");

        rules.MapGet("/", (AlertRuleStore store) => store.ListAsync())
            .WithName("ListAlertRules")
            .WithSummary("Lists every Alert Rule, enabled or not, oldest first.");

        rules.MapPost("/", async Task<Results<Created<AlertRule>, ValidationProblem>> (AlertRuleRequest request, AlertRuleStore store) =>
            {
                if (await store.ValidateAsync(request) is { Count: > 0 } errors)
                    return TypedResults.ValidationProblem(errors);
                var rule = await store.CreateAsync(request);
                return TypedResults.Created($"/api/alert-rules/{rule.Id}", rule);
            })
            .WithName("CreateAlertRule")
            .WithSummary("""
                Creates an enabled Alert Rule. A Device Rule (deviceId) replaces every Room Rule on the same Metric for its Device.
                A Room Rule covers the Devices placed in its Rooms (roomIds), or in any Room (allRooms), never Unassigned Devices.
                """);

        rules.MapPut("/{id:guid}", async Task<Results<Ok<AlertRule>, ValidationProblem, NotFound>> (Guid id, AlertRuleRequest request, AlertRuleStore store) =>
            {
                if (await store.ValidateAsync(request) is { Count: > 0 } errors)
                    return TypedResults.ValidationProblem(errors);
                return await store.UpdateAsync(id, request) is { } rule ? TypedResults.Ok(rule) : TypedResults.NotFound();
            })
            .WithName("EditAlertRule")
            .WithSummary("Rewrites an Alert Rule, keeping whether it is enabled.");

        rules.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, AlertRuleStore store) =>
                await store.DeleteAsync(id) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("DeleteAlertRule")
            .WithSummary("Deletes an Alert Rule.");

        rules.MapPost("/{id:guid}/enable", async Task<Results<NoContent, NotFound>> (Guid id, AlertRuleStore store) =>
                await store.SetEnabledAsync(id, true) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("EnableAlertRule")
            .WithSummary("Enables an Alert Rule.");

        rules.MapPost("/{id:guid}/disable", async Task<Results<NoContent, NotFound>> (Guid id, AlertRuleStore store) =>
                await store.SetEnabledAsync(id, false) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("DisableAlertRule")
            .WithSummary("Disables an Alert Rule without deleting it.");

        return app;
    }
}
