namespace Homestat.Api.Persons;

/// <summary>Someone who may be notified on WhatsApp. Not a dashboard user.</summary>
/// <param name="Phone">In international format: + and the country code, then the number, with no spaces.</param>
/// <param name="ApiKeyHint">The end of the Person's CallMeBot API key, so the Admin can tell which one is stored without it leaving the backend.</param>
/// <param name="IsAdmin">Whether the Person also gets system notifications, such as a Device going offline.</param>
/// <param name="RoomIds">The Rooms the Person is subscribed to.</param>
public sealed record Person(Guid Id, string Name, string Phone, string ApiKeyHint, bool IsAdmin, IReadOnlyList<Guid> RoomIds);

/// <param name="ApiKey">The key CallMeBot sent the Person when they opted in. Needed to create a Person; leave it out of an edit to keep it.</param>
/// <param name="RoomIds">The Rooms to subscribe the Person to; null or empty for none.</param>
public sealed record PersonRequest(string? Name, string? Phone, string? ApiKey, bool IsAdmin, IReadOnlyList<Guid>? RoomIds);
