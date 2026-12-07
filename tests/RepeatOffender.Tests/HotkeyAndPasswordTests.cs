using RepeatOffender.Core;

namespace RepeatOffender.Tests;

public sealed class HotkeyAndPasswordTests
{
    [Theory]
    [InlineData("Ctrl+Alt+V", Hotkey.Control | Hotkey.Alt, 'V')]
    [InlineData("shift + win + 5", Hotkey.Shift | Hotkey.Win, '5')]
    [InlineData("Ctrl+F12", Hotkey.Control, 0x7B)]
    [InlineData("Alt+Space", Hotkey.Alt, 0x20)]
    public void ParsesHotkeys(string gesture, uint modifiers, uint key)
    {
        Assert.True(Hotkey.TryParse(gesture, out var parsedModifiers, out var parsedKey));
        Assert.Equal(modifiers, parsedModifiers);
        Assert.Equal(key, parsedKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("V")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+V+B")]
    [InlineData("Ctrl+Banana")]
    public void RejectsBadHotkeys(string? gesture) => Assert.False(Hotkey.TryParse(gesture, out _, out _));

    [Fact]
    public void PasswordHasEachChosenKind()
    {
        for (var i = 0; i < 50; i++)
        {
            var password = PasswordGenerator.Generate(12);
            Assert.Equal(12, password.Length);
            Assert.Contains(password, char.IsAsciiLetter);
            Assert.Contains(password, char.IsAsciiDigit);
            Assert.Contains(password, c => !char.IsAsciiLetterOrDigit(c));
        }
    }

    [Fact]
    public void PasswordLeavesOutWhatIsTurnedOff()
    {
        var password = PasswordGenerator.Generate(40, numbers: false, symbols: false);
        Assert.All(password, c => Assert.True(char.IsAsciiLetter(c)));
    }
}
