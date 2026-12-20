namespace Homestat.Api.Tests.Harness;

public static class Announces
{
    /// <summary>An announce of a Metric that may conflict, beside humidity, whose Readings show when a message was stored.</summary>
    public static string TwoMetrics(string key, string unit) => $$"""
        {"name":"Hall","sensors":[{"key":"dht11","metrics":[
          {"key":"{{key}}","name":"Temperature","unit":"{{unit}}","kind":"numeric","interval":30},
          {"key":"humidity","name":"Humidity","unit":"%","kind":"numeric","interval":30}]}]}
        """;
}
