using System.Net;
using Homestat.Api.Tests.Harness;

namespace Homestat.Api.Tests;

// The home is in Lisbon, where a day starts at 00:00 UTC in winter and at 23:00 UTC the day before in summer.
public sealed class ComparisonTests(Infrastructure infra, SharedApp shared) : IClassFixture<SharedApp>
{
    private const string Announce = """
        {"name":"Thermometer","sensors":[{"key":"dht11","metrics":[{"key":"temperature","name":"Temperature","unit":"°C","kind":"numeric","interval":30}]}]}
        """;

    private const string MotionAnnounce = """
        {"name":"Motion detector","sensors":[{"key":"pir","metrics":[{"key":"motion","name":"Motion","kind":"boolean","interval":30}]}]}
        """;

    [Fact]
    public async Task The_same_month_in_two_years_is_compared_with_every_hour_counting_equally()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // Two Readings in one hour: December 2026's hours average 21, 24 and 15, so 20 over the month; by Reading it would be 20.25.
        await PublishAsync(app, device, "2026-12-02T10:10Z", 20);
        await PublishAsync(app, device, "2026-12-02T10:20Z", 22);
        await PublishAsync(app, device, "2026-12-02T11:10Z", 24);
        await PublishAsync(app, device, "2026-12-05T10:10Z", 15);
        await PublishAsync(app, device, "2027-12-02T10:10Z", 19);
        await PublishAsync(app, device, "2027-12-31T23:50Z", 20);
        app.Clock.SetUtcNow(At("2028-01-01T00:00Z"));

        var room = Assert.Single((await app.GetComparisonAsync("temperature", [kitchen.Id], ["2026-12", "2027-12"])).Rooms);

        Assert.Equal(kitchen, room.Room);
        Assert.Equal(
            [
                new Figures("2027-12", Average: 19.5, Min: 19, Max: 20, Difference: 0, DaysWithReadings: 2, Days: 31),
                new Figures("2026-12", Average: 20, Min: 15, Max: 24, Difference: 0.5, DaysWithReadings: 2, Days: 31),
            ],
            room.Periods.Select(FiguresOf));
        Assert.Equal([new PointView(2, 19), new PointView(31, 20)], room.Periods[0].Points);
        Assert.Equal([new PointView(2, 22.5), new PointView(5, 15)], room.Periods[1].Points);
    }

    [Fact]
    public async Task Readings_either_side_of_the_homes_midnight_count_for_the_months_they_fall_in_there()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // 23:30 on 30 June and 00:10 on 1 July in Lisbon, both 30 June in UTC.
        await PublishAsync(app, device, "2027-06-30T22:30Z", 10);
        await PublishAsync(app, device, "2027-06-30T23:10Z", 30);
        app.Clock.SetUtcNow(At("2027-07-31T23:00Z"));

        var room = Assert.Single((await app.GetComparisonAsync("temperature", [kitchen.Id], ["2027-06", "2027-07"])).Rooms);

        Assert.Equal(
            [
                new Figures("2027-07", Average: 30, Min: 30, Max: 30, Difference: 0, DaysWithReadings: 1, Days: 31),
                new Figures("2027-06", Average: 10, Min: 10, Max: 10, Difference: -20, DaysWithReadings: 1, Days: 30),
            ],
            room.Periods.Select(FiguresOf));
        Assert.Equal([new PointView(1, 30)], room.Periods[0].Points);
        Assert.Equal([new PointView(30, 10)], room.Periods[1].Points);
    }

    [Fact]
    public async Task A_day_with_a_daylight_saving_change_runs_from_midnight_to_midnight_in_the_home()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // 28 March 2027 has 23 hours in Lisbon, from 00:00 to 23:00 UTC.
        await PublishAsync(app, device, "2027-03-28T00:10Z", 10);
        await PublishAsync(app, device, "2027-03-28T22:30Z", 14);
        await PublishAsync(app, device, "2027-03-28T23:10Z", 18);
        // 31 October 2027 has 25, from 23:00 UTC the day before to midnight UTC.
        await PublishAsync(app, device, "2027-10-30T23:10Z", 13);
        await PublishAsync(app, device, "2027-10-31T23:30Z", 17);
        app.Clock.SetUtcNow(At("2027-11-01T00:00Z"));

        var room = Assert.Single((await app.GetComparisonAsync("temperature", [kitchen.Id], ["2027-03", "2027-10"])).Rooms);

        Assert.Equal(
            [
                new Figures("2027-10", Average: 15, Min: 13, Max: 17, Difference: 0, DaysWithReadings: 1, Days: 31),
                new Figures("2027-03", Average: 14, Min: 10, Max: 18, Difference: -1, DaysWithReadings: 2, Days: 31),
            ],
            room.Periods.Select(FiguresOf));
        Assert.Equal([new PointView(31, 15)], room.Periods[0].Points);
        Assert.Equal([new PointView(28, 12), new PointView(29, 18)], room.Periods[1].Points);
    }

    [Fact]
    public async Task Each_room_gets_the_readings_of_a_device_while_it_was_there_and_an_empty_month_without_any()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        var office = await app.CreateRoomAsync("Office");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await PublishAsync(app, device, "2026-12-10T10:10Z", 20);
        (await app.PlaceDeviceAsync(device.Id, office.Id)).EnsureSuccessStatusCode();
        await PublishAsync(app, device, "2026-12-20T10:10Z", 10);
        await PublishAsync(app, device, "2027-01-20T10:10Z", 12);
        app.Clock.SetUtcNow(At("2027-02-01T00:00Z"));

        var rooms = (await app.GetComparisonAsync("temperature", [office.Id, kitchen.Id], ["2027-01", "2026-12"])).Rooms;

        Assert.Equal([kitchen, office], rooms.Select(r => r.Room));
        Assert.Equal(
            [
                new Figures("2027-01", Average: null, Min: null, Max: null, Difference: null, DaysWithReadings: 0, Days: 31),
                new Figures("2026-12", Average: 20, Min: 20, Max: 20, Difference: null, DaysWithReadings: 1, Days: 31),
            ],
            rooms[0].Periods.Select(FiguresOf));
        Assert.Empty(rooms[0].Periods[0].Points);
        Assert.Equal([new PointView(10, 20)], rooms[0].Periods[1].Points);
        Assert.Equal(
            [
                new Figures("2027-01", Average: 12, Min: 12, Max: 12, Difference: 0, DaysWithReadings: 1, Days: 31),
                new Figures("2026-12", Average: 10, Min: 10, Max: 10, Difference: -2, DaysWithReadings: 1, Days: 31),
            ],
            rooms[1].Periods.Select(FiguresOf));
        Assert.Equal([new PointView(20, 10)], rooms[1].Periods[1].Points);
    }

    [Fact]
    public async Task Months_are_still_compared_once_their_raw_readings_are_dropped()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await PublishAsync(app, device, "2026-12-30T10:10Z", 20);
        await PublishAsync(app, device, "2026-12-30T10:20Z", 23);
        await PublishAsync(app, device, "2027-01-05T10:10Z", 22);

        app.Clock.SetUtcNow(At("2027-03-15T00:00Z"));
        await app.Logs.WaitForAsync(e => e.Message.StartsWith("Dropped raw Readings received before"), "raw Readings to be dropped");

        var room = Assert.Single((await app.GetComparisonAsync("temperature", [kitchen.Id], ["2026-12", "2027-01"])).Rooms);
        Assert.Equal(
            [
                new Figures("2027-01", Average: 22, Min: 22, Max: 22, Difference: 0, DaysWithReadings: 1, Days: 31),
                new Figures("2026-12", Average: 21.5, Min: 20, Max: 23, Difference: -0.5, DaysWithReadings: 1, Days: 31),
            ],
            room.Periods.Select(FiguresOf));
    }

    [Fact]
    public async Task While_a_month_is_unfinished_every_months_figures_cover_only_as_many_days_as_it_has_completed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // 31 January is past the 30 days March has completed: with it January would average 25.
        await PublishAsync(app, device, "2027-01-05T10:10Z", 20);
        await PublishAsync(app, device, "2027-01-31T10:10Z", 30);
        await PublishAsync(app, device, "2027-02-28T10:10Z", 16);
        await PublishAsync(app, device, "2027-03-02T10:10Z", 18);
        await PublishAsync(app, device, "2027-03-30T10:10Z", 21);
        // 00:10 on 31 March in Lisbon, so today, though still the 30th in UTC.
        await PublishAsync(app, device, "2027-03-30T23:10Z", 40);

        var comparison = await app.GetComparisonAsync("temperature", [kitchen.Id], ["2027-01", "2027-02", "2027-03"]);

        Assert.Equal(30, comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2027-03", Average: 19.5, Min: 18, Max: 21, Difference: 0, DaysWithReadings: 2, Days: 30),
                new Figures("2027-02", Average: 16, Min: 16, Max: 16, Difference: -3.5, DaysWithReadings: 1, Days: 28),
                new Figures("2027-01", Average: 20, Min: 20, Max: 20, Difference: 0.5, DaysWithReadings: 1, Days: 30),
            ],
            periods.Select(FiguresOf));
        Assert.Equal([(31, 30), (28, 28), (31, 31)], periods.Select(p => (p.Length, p.Completed)));
        Assert.Equal([new PointView(2, 18), new PointView(30, 21)], periods[0].Points);
        Assert.Equal([new PointView(28, 16)], periods[1].Points);
        Assert.Equal([new PointView(5, 20), new PointView(31, 30)], periods[2].Points);
    }

    [Fact]
    public async Task With_a_month_that_started_today_there_are_no_figures_but_finished_months_keep_their_points()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await PublishAsync(app, device, "2026-12-01T10:10Z", 20);
        await PublishAsync(app, device, "2026-12-31T10:10Z", 24);
        await PublishAsync(app, device, "2027-01-01T10:10Z", 22);

        var comparison = await app.GetComparisonAsync("temperature", [kitchen.Id], ["2026-12", "2027-01"]);

        Assert.Equal(0, comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2027-01", Average: null, Min: null, Max: null, Difference: null, DaysWithReadings: 0, Days: 0),
                new Figures("2026-12", Average: null, Min: null, Max: null, Difference: null, DaysWithReadings: 0, Days: 0),
            ],
            periods.Select(FiguresOf));
        Assert.Empty(periods[0].Points);
        Assert.Equal([new PointView(1, 20), new PointView(31, 24)], periods[1].Points);
    }

    [Fact]
    public async Task A_month_is_offered_from_its_first_reading_latest_first_with_whether_a_completed_day_has_any()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();
        await PublishAsync(app, device, "2027-01-10T10:10Z", 20);
        // 00:10 on 1 June in Lisbon, still May in UTC.
        await PublishAsync(app, device, "2027-05-31T23:10Z", 20);

        app.Clock.SetUtcNow(At("2027-06-01T22:59Z"));
        Assert.Equal(
            [new PeriodOptionView("2027-06", HasReadingsBeforeToday: false), new PeriodOptionView("2027-01", HasReadingsBeforeToday: true)],
            (await app.GetComparisonOptionsAsync("temperature")).Months);

        app.Clock.SetUtcNow(At("2027-06-01T23:00Z"));
        Assert.Equal(
            [new PeriodOptionView("2027-06", HasReadingsBeforeToday: true), new PeriodOptionView("2027-01", HasReadingsBeforeToday: true)],
            (await app.GetComparisonOptionsAsync("temperature")).Months);
    }

    [Fact]
    public async Task A_winter_runs_from_december_to_the_end_of_february_and_is_compared_with_any_other_season()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // December has 31 days, so 1 January is the winter's 32nd and 28 February its 90th and last.
        await PublishAsync(app, device, "2026-12-01T10:10Z", 10);
        await PublishAsync(app, device, "2027-01-01T00:10Z", 14);
        await PublishAsync(app, device, "2027-02-28T23:10Z", 18);
        await PublishAsync(app, device, "2027-03-01T00:10Z", 50);
        await PublishAsync(app, device, "2027-06-15T10:10Z", 26);
        // 23:30 on 31 August in Lisbon, the summer's 92nd and last day.
        await PublishAsync(app, device, "2027-08-31T22:30Z", 30);
        app.Clock.SetUtcNow(At("2027-08-31T23:00Z"));

        var options = await app.GetComparisonOptionsAsync("temperature");
        Assert.Equal(
            [
                new PeriodOptionView("2027-summer", HasReadingsBeforeToday: true),
                new PeriodOptionView("2027-spring", HasReadingsBeforeToday: true),
                new PeriodOptionView("2026-winter", HasReadingsBeforeToday: true),
            ],
            options.Seasons);
        Assert.Equal(
            [new PeriodOptionView("2027", HasReadingsBeforeToday: true), new PeriodOptionView("2026", HasReadingsBeforeToday: true)],
            options.Years);

        var comparison = await app.GetComparisonAsync("temperature", [kitchen.Id], ["2026-winter", "2027-summer"]);

        Assert.Null(comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2027-summer", Average: 28, Min: 26, Max: 30, Difference: 0, DaysWithReadings: 2, Days: 92),
                new Figures("2026-winter", Average: 14, Min: 10, Max: 18, Difference: -14, DaysWithReadings: 3, Days: 90),
            ],
            periods.Select(FiguresOf));
        Assert.Equal([(92, 92), (90, 90)], periods.Select(p => (p.Length, p.Completed)));
        Assert.Equal([new PointView(15, 26), new PointView(92, 30)], periods[0].Points);
        Assert.Equal([new PointView(1, 10), new PointView(32, 14), new PointView(90, 18)], periods[1].Points);
    }

    [Fact]
    public async Task While_a_winter_is_unfinished_the_one_before_is_cut_to_as_many_days()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // 33 days of the later winter are over on 3 January; with all its days the earlier one would average 16.
        await PublishAsync(app, device, "2026-12-01T10:10Z", 10);
        await PublishAsync(app, device, "2027-01-01T10:10Z", 14);
        await PublishAsync(app, device, "2027-02-10T10:10Z", 24);
        await PublishAsync(app, device, "2027-12-10T10:10Z", 15);
        await PublishAsync(app, device, "2028-01-02T10:10Z", 17);
        await PublishAsync(app, device, "2028-01-03T10:10Z", 40);

        var comparison = await app.GetComparisonAsync("temperature", [kitchen.Id], ["2026-winter", "2027-winter"]);

        Assert.Equal(33, comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2027-winter", Average: 16, Min: 15, Max: 17, Difference: 0, DaysWithReadings: 2, Days: 33),
                new Figures("2026-winter", Average: 12, Min: 10, Max: 14, Difference: -4, DaysWithReadings: 2, Days: 33),
            ],
            periods.Select(FiguresOf));
        // The later winter has a 29 February.
        Assert.Equal([(91, 33), (90, 90)], periods.Select(p => (p.Length, p.Completed)));
        Assert.Equal([new PointView(10, 15), new PointView(33, 17)], periods[0].Points);
        Assert.Equal([new PointView(1, 10), new PointView(32, 14), new PointView(72, 24)], periods[1].Points);
    }

    [Fact]
    public async Task A_years_points_are_its_complete_months_though_the_days_of_the_month_under_way_count_in_its_figures()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(Announce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // On 10 March 2028, a leap year, 69 days are over: up to 10 March in 2027, whose 11 March is past them.
        await PublishAsync(app, device, "2027-02-14T10:10Z", 17);
        await PublishAsync(app, device, "2027-03-10T10:10Z", 20);
        await PublishAsync(app, device, "2027-03-11T10:10Z", 50);
        // January's hours average 20; averaging its days would give 22.5.
        await PublishAsync(app, device, "2028-01-05T10:10Z", 10);
        await PublishAsync(app, device, "2028-01-05T11:10Z", 20);
        await PublishAsync(app, device, "2028-01-06T10:10Z", 30);
        await PublishAsync(app, device, "2028-03-02T10:10Z", 12);
        app.Clock.SetUtcNow(At("2028-03-10T12:00Z"));

        var comparison = await app.GetComparisonAsync("temperature", [kitchen.Id], ["2028", "2027"]);

        Assert.Equal(69, comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2028", Average: 18, Min: 10, Max: 30, Difference: 0, DaysWithReadings: 3, Days: 69),
                new Figures("2027", Average: 18.5, Min: 17, Max: 20, Difference: 0.5, DaysWithReadings: 2, Days: 69),
            ],
            periods.Select(FiguresOf));
        Assert.Equal([(12, 2), (12, 12)], periods.Select(p => (p.Length, p.Completed)));
        Assert.Equal([new PointView(1, 20)], periods[0].Points);
        Assert.Equal([new PointView(2, 17), new PointView(3, 35)], periods[1].Points);
    }

    [Fact]
    public async Task A_yes_no_metric_is_compared_by_its_share_of_yes_with_every_hour_counting_equally_and_no_minimum_or_maximum()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(MotionAnnounce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // December's hours are yes for 1/4, 1, 1 and 0 of their Readings, so 9/16 over the month; by Reading it would be 3/7, by day 3/8.
        await PublishMotionAsync(app, device, "2026-12-02T10:10Z", true);
        await PublishMotionAsync(app, device, "2026-12-02T10:20Z", false);
        await PublishMotionAsync(app, device, "2026-12-02T10:30Z", false);
        await PublishMotionAsync(app, device, "2026-12-02T10:40Z", false);
        await PublishMotionAsync(app, device, "2026-12-02T11:10Z", true);
        await PublishMotionAsync(app, device, "2026-12-02T12:10Z", true);
        await PublishMotionAsync(app, device, "2026-12-05T10:10Z", false);
        await PublishMotionAsync(app, device, "2027-01-03T10:10Z", true);
        await PublishMotionAsync(app, device, "2027-01-03T10:20Z", false);
        app.Clock.SetUtcNow(At("2027-02-01T00:00Z"));

        var room = Assert.Single((await app.GetComparisonAsync("motion", [kitchen.Id], ["2026-12", "2027-01"])).Rooms);

        Assert.Equal(
            [
                new Figures("2027-01", Average: 0.5, Min: null, Max: null, Difference: 0, DaysWithReadings: 1, Days: 31),
                new Figures("2026-12", Average: 0.5625, Min: null, Max: null, Difference: 0.0625, DaysWithReadings: 2, Days: 31),
            ],
            room.Periods.Select(FiguresOf));
        Assert.Equal([new PointView(3, 0.5)], room.Periods[0].Points);
        Assert.Equal([new PointView(2, 0.75), new PointView(5, 0)], room.Periods[1].Points);
    }

    [Fact]
    public async Task A_yes_no_metrics_years_are_cut_to_the_days_the_one_under_way_has_completed()
    {
        await using var app = await HomestatApp.StartAsync(infra);
        await using var device = await app.AnnouncedDeviceAsync(MotionAnnounce);
        var kitchen = await app.CreateRoomAsync("Kitchen");
        (await app.PlaceDeviceAsync(device.Id, kitchen.Id)).EnsureSuccessStatusCode();

        // 69 days are over on 10 March 2028, up to 10 March in 2027: with 11 March its share would be 3/4, not 5/8.
        await PublishMotionAsync(app, device, "2027-02-14T10:10Z", true);
        await PublishMotionAsync(app, device, "2027-03-10T10:10Z", true);
        await PublishMotionAsync(app, device, "2027-03-10T10:20Z", false);
        await PublishMotionAsync(app, device, "2027-03-10T10:30Z", false);
        await PublishMotionAsync(app, device, "2027-03-10T10:40Z", false);
        await PublishMotionAsync(app, device, "2027-03-11T10:10Z", true);
        // January's hours are 3/4 yes; by day it would be 1/2. The year's are 1/2 yes; by month it would be 3/8.
        await PublishMotionAsync(app, device, "2028-01-05T10:10Z", true);
        await PublishMotionAsync(app, device, "2028-01-05T11:10Z", true);
        await PublishMotionAsync(app, device, "2028-01-05T12:10Z", true);
        await PublishMotionAsync(app, device, "2028-01-06T10:10Z", false);
        await PublishMotionAsync(app, device, "2028-03-02T10:10Z", false);
        await PublishMotionAsync(app, device, "2028-03-02T11:10Z", false);
        app.Clock.SetUtcNow(At("2028-03-10T12:00Z"));

        var comparison = await app.GetComparisonAsync("motion", [kitchen.Id], ["2028", "2027"]);

        Assert.Equal(69, comparison.FirstDays);
        var periods = Assert.Single(comparison.Rooms).Periods;
        Assert.Equal(
            [
                new Figures("2028", Average: 0.5, Min: null, Max: null, Difference: 0, DaysWithReadings: 3, Days: 69),
                new Figures("2027", Average: 0.625, Min: null, Max: null, Difference: 0.125, DaysWithReadings: 2, Days: 69),
            ],
            periods.Select(FiguresOf));
        Assert.Equal([new PointView(1, 0.75)], periods[0].Points);
        Assert.Equal([new PointView(2, 1), new PointView(3, 0.625)], periods[1].Points);
    }

    // The backend's clock stands at 1 December 2026.
    [Theory]
    [InlineData("")]
    [InlineData("2026-11")]
    [InlineData("2026-11,2026-10,2026-09,2026-08,2026-07,2026-06")]
    [InlineData("2026-11,2026-11")]
    [InlineData("2026-11,2026-13")]
    [InlineData("2026-11,2026-1")]
    [InlineData("2026-11,2026-10-01")]
    [InlineData("2026-11,October")]
    [InlineData("2026-11,2027-01")]
    [InlineData("2026-autumn,2027-spring")]
    [InlineData("2026-autumn,2026-monsoon")]
    [InlineData("2026,26")]
    [InlineData("2026,2027")]
    [InlineData("2026-11,2026-autumn")]
    [InlineData("2026-11,2025")]
    [InlineData("2025-autumn,2025")]
    public async Task Anything_but_two_to_five_different_periods_of_one_kind_that_have_started_is_rejected(string periods)
    {
        var response = await shared.App.GetComparisonResponseAsync(
            "temperature", [Guid.NewGuid()], periods.Split(',', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_comparison_without_a_room_is_rejected()
    {
        var response = await shared.App.GetComparisonResponseAsync("temperature", [], ["2026-10", "2026-11"]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_unknown_room_or_metric_is_not_found()
    {
        await using var device = await shared.App.AnnouncedDeviceAsync(Announce);
        var kitchen = await shared.App.CreateRoomAsync("Kitchen");
        string[] months = ["2026-10", "2026-11"];

        Assert.Equal(HttpStatusCode.OK, (await shared.App.GetComparisonResponseAsync("temperature", [kitchen.Id], months)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await shared.App.GetComparisonResponseAsync("temperature", [kitchen.Id, Guid.NewGuid()], months)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await shared.App.GetComparisonResponseAsync("m_" + FakeDevice.NewId(), [kitchen.Id], months)).StatusCode);
    }

    private static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    private static Task PublishAsync(HomestatApp app, FakeDevice device, string at, int temperature) =>
        app.PublishReadingsAsync(device, At(at), $$"""{"temperature":{{temperature}}}""");

    private static Task PublishMotionAsync(HomestatApp app, FakeDevice device, string at, bool motion) =>
        app.PublishReadingsAsync(device, At(at), $$"""{"motion":{{(motion ? "true" : "false")}}}""");

    private static Figures FiguresOf(PeriodView p) => new(p.Period, p.Average, p.Min, p.Max, p.Difference, p.DaysWithReadings, p.Days);

    private sealed record Figures(string Period, double? Average, double? Min, double? Max, double? Difference, int DaysWithReadings, int Days);
}
