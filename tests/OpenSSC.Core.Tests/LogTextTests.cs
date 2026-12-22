using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Core.Tests;

public class LogTextTests
{
    [Theory]
    [InlineData("host 00:00:5E:00:53:0A connected", "host 00:00:5E:··:··:·· connected")]
    [InlineData("adapter 00-00-5e-00-53-0a, on", "adapter 00-00-5e-··:··:··, on")]
    [InlineData("T2 3701" + "30303A30303A35453A30303A35333A3041" + "0442", "T2 3701" + "30303A30303A35453A" + "················" + "0442")]
    [InlineData("12:34:56 volume 3A3A", "12:34:56 volume 3A3A")]
    public void Addresses_AreHalfHidden(string line, string expected) => Assert.Equal(expected, LogText.MaskAddresses(line));

    [Theory]
    [InlineData("", "")]
    [InlineData("0601", "0601")]
    [InlineData("060102", "0601… (3 bytes)")]
    public void Brief_SaysWhichMessageItIs(string payload, string expected) => Assert.Equal(expected, LogText.Brief(Convert.FromHexString(payload)));
}
