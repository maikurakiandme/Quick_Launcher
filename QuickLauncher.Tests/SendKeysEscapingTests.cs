using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

public sealed class SendKeysEscapingTests
{
    [Theory]
    [InlineData(@"C:\plain\path", @"C:\plain\path")]
    [InlineData(@"C:\a+b", @"C:\a{+}b")]
    [InlineData(@"C:\a^b", @"C:\a{^}b")]
    [InlineData(@"C:\a%b", @"C:\a{%}b")]
    [InlineData(@"C:\a(b)c", @"C:\a{(}b{)}c")]
    [InlineData(@"C:\a{b}c", @"C:\a{{}b}}c")]
    [InlineData(@"C:\a[b]c", @"C:\a{[}b{]}c")]
    public void Escapes_sendkeys_special_characters(string input, string expected)
        => Assert.Equal(expected, SendKeysService.Escape(input));
}
