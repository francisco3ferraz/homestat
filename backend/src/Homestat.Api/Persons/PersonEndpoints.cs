using Microsoft.AspNetCore.Http.HttpResults;

namespace Homestat.Api.Persons;

public static class PersonEndpoints
{
    public static IEndpointRouteBuilder MapPersonEndpoints(this IEndpointRouteBuilder app)
    {
        var persons = app.MapGroup("/api/persons").WithTags("Persons");

        persons.MapGet("/", (PersonRegistry registry) => registry.ListAsync())
            .WithName("ListPersons")
            .WithSummary("Lists every Person, by name, with the Rooms they are subscribed to. API keys are only ever hinted at.");

        persons.MapPost("/", async Task<Results<Created<Person>, ValidationProblem>> (PersonRequest request, PersonRegistry registry) =>
            {
                if (await registry.ValidateAsync(request, creating: true) is { Count: > 0 } errors)
                    return TypedResults.ValidationProblem(errors);
                var person = await registry.CreateAsync(request);
                return TypedResults.Created($"/api/persons/{person.Id}", person);
            })
            .WithName("CreatePerson")
            .WithSummary("Adds a Person, subscribed to the given Rooms. They must have opted in to CallMeBot to get its API key.");

        persons.MapPut("/{id:guid}", async Task<Results<Ok<Person>, ValidationProblem, NotFound>> (Guid id, PersonRequest request, PersonRegistry registry) =>
            {
                if (await registry.ValidateAsync(request, creating: false) is { Count: > 0 } errors)
                    return TypedResults.ValidationProblem(errors);
                return await registry.EditAsync(id, request) is { } person ? TypedResults.Ok(person) : TypedResults.NotFound();
            })
            .WithName("EditPerson")
            .WithSummary("Rewrites a Person and replaces their Subscriptions. Leave apiKey out to keep the one they have.");

        persons.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (Guid id, PersonRegistry registry) =>
                await registry.DeleteAsync(id) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("DeletePerson")
            .WithSummary("Deletes a Person and their Subscriptions.");

        return app;
    }
}
