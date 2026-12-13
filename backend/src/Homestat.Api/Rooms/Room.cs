namespace Homestat.Api.Rooms;

public sealed record Room(Guid Id, string Name);

public sealed record RoomRequest(string Name);

/// <param name="PersonIds">Every Person to be subscribed to the Room; anyone left out is unsubscribed.</param>
public sealed record RoomSubscribersRequest(IReadOnlyList<Guid>? PersonIds);
