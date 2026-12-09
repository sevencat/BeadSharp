using System.Text;
using BeadSharp.Core.Auth;
using Xunit;

namespace BeadSharp.Tests;

public class SessionTokensTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 0, 0, 0, TimeSpan.Zero);

    private static SessionTokens NewTokens() => new(Encoding.UTF8.GetBytes("0123456789abcdef0123456789abcdef"))
    {
        Lifetime = TimeSpan.FromHours(12)
    };

    [Fact]
    public void Issue_then_validate_roundtrips_the_user_name()
    {
        var tokens = NewTokens();

        var token = tokens.Issue("alice", Now);

        Assert.True(tokens.TryValidate(token, Now, out var user));
        Assert.Equal("alice", user);
    }

    [Fact]
    public void Tokens_survive_additional_whitespace_in_the_user_name()
    {
        var tokens = NewTokens();

        var token = tokens.Issue("  bob  ", Now);

        Assert.True(tokens.TryValidate(token, Now, out var user));
        Assert.Equal("bob", user);
    }

    [Fact]
    public void Expired_tokens_are_rejected()
    {
        var tokens = NewTokens();
        var token = tokens.Issue("alice", Now);

        Assert.False(tokens.TryValidate(token, Now.AddHours(13), out _));
        Assert.True(tokens.TryValidate(token, Now.AddHours(11), out _));
    }

    [Fact]
    public void Tampered_payload_or_signature_is_rejected()
    {
        var tokens = NewTokens();
        var token = tokens.Issue("alice", Now);
        var dot = token.IndexOf('.');

        // 换掉用户名：签名对不上
        var forgedPayload = Convert.ToBase64String(Encoding.UTF8.GetBytes("mallory|99999999999"))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Assert.False(tokens.TryValidate($"{forgedPayload}{token[dot..]}", Now, out _));

        // 破坏签名
        var brokenSignature = token[..(dot + 1)] + new string('A', token.Length - dot - 1);
        Assert.False(tokens.TryValidate(brokenSignature, Now, out _));
    }

    [Fact]
    public void Tokens_signed_with_another_key_do_not_validate()
    {
        var issued = NewTokens().Issue("alice", Now);
        var other = new SessionTokens(Encoding.UTF8.GetBytes("ffffffffffffffffffffffffffffffff"));

        Assert.False(other.TryValidate(issued, Now, out _));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no-dot-here")]
    [InlineData(".")]
    [InlineData("abc.")]
    [InlineData(".abc")]
    public void Malformed_tokens_are_rejected_instead_of_throwing(string? token)
    {
        var tokens = NewTokens();

        Assert.False(tokens.TryValidate(token, Now, out var user));
        Assert.Equal("", user);
    }

    [Fact]
    public void Issue_requires_a_user_name()
    {
        var tokens = NewTokens();

        Assert.Throws<ArgumentException>(() => tokens.Issue("   ", Now));
    }
}
