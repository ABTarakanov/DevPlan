using DevPlan.Api.Auth;

namespace DevPlan.UnitTests.Auth;

public sealed class TotpTests
{
    private static readonly byte[] Key = System.Text.Encoding.ASCII.GetBytes("12345678901234567890");

    [Fact]
    public void Code_is_six_digits()
    {
        var code = Totp.Code(Key, Totp.TimeStep(DateTimeOffset.UnixEpoch));

        Assert.Equal(6, code.Length);
        Assert.All(code, c => Assert.True(char.IsAsciiDigit(c)));
    }

    [Fact]
    public void Match_accepts_current_code_and_rejects_reuse()
    {
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var step = Totp.TimeStep(now);
        var code = Totp.Code(Key, step);

        Assert.Equal(step, Totp.Match(Key, code, now, lastUsedStep: null));
        Assert.Null(Totp.Match(Key, code, now, lastUsedStep: step));
    }

    [Fact]
    public void Match_accepts_previous_step_and_rejects_wrong_code()
    {
        var now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        var previous = Totp.TimeStep(now) - 1;

        Assert.NotNull(Totp.Match(Key, Totp.Code(Key, previous), now, lastUsedStep: null));
        Assert.Null(Totp.Match(Key, "000000", now, lastUsedStep: null));
    }

    [Fact]
    public void FromBase32_ignores_spaces_case_and_padding()
    {
        Assert.Equal(
            Totp.FromBase32("JBSWY3DPEHPK3PXP"),
            Totp.FromBase32("jbsw y3dp ehpk 3pxp="));
    }
}
