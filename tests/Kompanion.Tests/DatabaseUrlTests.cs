using Kompanion.Data;
using Npgsql;

namespace Kompanion.Tests;

public class DatabaseUrlTests
{
    private static NpgsqlConnectionStringBuilder Parse(string url) => new(DatabaseUrl.ToNpgsqlConnectionString(url));

    [Theory]
    [InlineData("postgresql://kompanion:secret@db.example:6543/game")]
    [InlineData("postgres://kompanion:secret@db.example:6543/game")]
    public void Converts_every_part_of_the_url(string url)
    {
        var result = Parse(url);

        Assert.Equal("db.example", result.Host);
        Assert.Equal(6543, result.Port);
        Assert.Equal("game", result.Database);
        Assert.Equal("kompanion", result.Username);
        Assert.Equal("secret", result.Password);
    }

    [Fact]
    public void Uses_the_default_port_when_missing() =>
        Assert.Equal(5432, Parse("postgresql://u:p@db.example/game").Port);

    [Theory]
    [InlineData("p%40ss%3Aw%2Frd%25", "p@ss:w/rd%")]
    [InlineData("a;b=c'd", "a;b=c'd")]
    [InlineData("one:two", "one:two")]
    public void Keeps_special_characters_in_the_password(string encoded, string expected) =>
        Assert.Equal(expected, Parse($"postgresql://u:{encoded}@db.example/game").Password);

    [Theory]
    [InlineData("require", SslMode.Require)]
    [InlineData("verify-full", SslMode.VerifyFull)]
    public void Reads_sslmode(string value, SslMode expected) =>
        Assert.Equal(expected, Parse($"postgresql://u:p@db.example/game?sslmode={value}").SslMode);

    [Theory]
    [InlineData("not a url")]
    [InlineData("mysql://u:hunter2@db.example/game")]
    [InlineData("postgresql://u:hunter2@db.example")]
    [InlineData("postgresql://u:hunter2@db.example/game?sslmode=nope")]
    public void Rejects_bad_urls_without_leaking_the_password(string url)
    {
        var error = Assert.Throws<FormatException>(() => DatabaseUrl.ToNpgsqlConnectionString(url));
        Assert.DoesNotContain("hunter2", error.Message);
    }
}
