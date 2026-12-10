namespace Homestat.Api.Rooms;

public sealed record Room(Guid Id, string Name);

public sealed record RoomRequest(string Name);
