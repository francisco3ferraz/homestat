using Homestat.Api.Persons;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Homestat.Api.Rooms;

public static class RoomEndpoints
{
    public static IEndpointRouteBuilder MapRoomEndpoints(this IEndpointRouteBuilder app)
    {
        var rooms = app.MapGroup("/api/rooms").WithTags("Rooms");

        rooms.MapGet("/", (RoomRegistry registry) => registry.ListAsync())
            .WithName("ListRooms")
            .WithSummary("Lists every Room, by name.");

        rooms.MapPost("/", async Task<Results<Created<Room>, ValidationProblem, Conflict<ProblemDetails>>> (RoomRequest request, RoomRegistry registry) =>
            {
                if (ValidName(request.Name) is not { } name)
                    return NameRequired();
                return await registry.CreateAsync(name) is { } room
                    ? TypedResults.Created($"/api/rooms/{room.Id}", room)
                    : NameTaken(name);
            })
            .WithName("CreateRoom")
            .WithSummary("Creates a Room. Room names are unique, ignoring case.");

        rooms.MapPut("/{id:guid}", async Task<Results<Ok<Room>, ValidationProblem, NotFound, Conflict<ProblemDetails>>> (Guid id, RoomRequest request, RoomRegistry registry) =>
            {
                if (ValidName(request.Name) is not { } name)
                    return NameRequired();
                return await registry.RenameAsync(id, name) switch
                {
                    RoomRegistry.RenameResult.Renamed renamed => TypedResults.Ok(renamed.Room),
                    RoomRegistry.RenameResult.NameTaken => NameTaken(name),
                    _ => TypedResults.NotFound(),
                };
            })
            .WithName("RenameRoom")
            .WithSummary("Renames a Room.");

        rooms.MapPut("/{id:guid}/subscribers", async Task<Results<NoContent, ValidationProblem, NotFound>> (Guid id, RoomSubscribersRequest request, PersonRegistry persons) =>
            {
                if (request.PersonIds is not { } personIds)
                    return SubscribersProblem("Give the full list of Persons to subscribe; an empty list for none.");
                return await persons.SetSubscribersAsync(id, personIds) switch
                {
                    PersonRegistry.SetSubscribersResult.Set => TypedResults.NoContent(),
                    PersonRegistry.SetSubscribersResult.UnknownPerson => SubscribersProblem("There is no such Person."),
                    _ => TypedResults.NotFound(),
                };
            })
            .WithName("SetRoomSubscribers")
            .WithSummary("Replaces who is subscribed to a Room with exactly the given Persons, all or nothing.");

        rooms.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, RoomRegistry registry) =>
                await registry.DeleteAsync(id) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("DeleteRoom")
            .WithSummary("Deletes a Room. Its Devices become Unassigned Devices.");

        return app;
    }

    private static string? ValidName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static ValidationProblem NameRequired() =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["A Room needs a name."] });

    private static ValidationProblem SubscribersProblem(string problem) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["personIds"] = [problem] });

    private static Conflict<ProblemDetails> NameTaken(string name) =>
        TypedResults.Conflict(new ProblemDetails { Detail = $"There is already a Room called \"{name}\"." });
}
