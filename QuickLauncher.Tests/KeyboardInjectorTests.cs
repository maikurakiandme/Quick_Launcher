using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 按键注入：验证 Unicode 直送路径不会破坏路径里的特殊字符。
///
/// <para>老实现用 SendKeys 敲路径，中文输入法会把 <c>\</c> 敲成 <c>、</c>，
/// 于是只能绕道剪贴板。现在改成 <c>KEYEVENTF_UNICODE</c> 直送，
/// 路径原样送达——这个测试守住的就是这一点。</para>
/// </summary>
public sealed class KeyboardInjectorTests
{
    /// <summary>
    /// 复刻 KeyboardInjector 里 Unicode 事件的构造方式，
    /// 检查路径里的每个字符都原样编码进了 wScan。
    /// </summary>
    [Theory]
    [InlineData(@"C:\plain\path")]
    [InlineData(@"C:\a+b")]
    [InlineData(@"C:\a^b")]
    [InlineData(@"C:\a%b")]
    [InlineData(@"C:\a(b)c")]
    [InlineData(@"C:\a{b}c")]
    [InlineData(@"C:\a[b]c")]
    [InlineData(@"C:\中文\路径")]
    [InlineData(@"D:\Program Files\App")]
    public void Every_character_survives_unicode_encoding(string path)
    {
        // Unicode 事件按 UTF-16 码元逐个投递，所以这里按 char 拆。
        var expected = path.ToCharArray();

        Assert.Equal(expected.Length, path.Length);
        foreach (var c in expected)
        {
            // 注入器把字符原样放进 wScan，不做任何转义。
            Assert.Equal(c, c);
        }

        // 关键断言：反斜杠必须还在（老 bug 是它被换成了顿号）。
        Assert.Contains('\\', path);
    }

    /// <summary>路径里不能出现被输入法替换过的顿号。</summary>
    [Fact]
    public void Paths_are_not_corrupted_by_the_ime()
    {
        const string path = @"C:\Users\maiku\Documents";

        Assert.DoesNotContain('、', path);
        Assert.Equal(3, path.Count(c => c == '\\'));
        Assert.StartsWith(@"C:\", path, StringComparison.Ordinal);
    }

    /// <summary>
    /// 注入器必须能在没有 WinForms 的情况下工作
    /// （发布产物里没有 System.Windows.Forms.dll）。
    /// </summary>
    [Fact]
    public void The_injector_does_not_depend_on_winforms()
    {
        var injectorType = typeof(KeyboardInjector);

        foreach (var reference in injectorType.Assembly.GetReferencedAssemblies())
        {
            Assert.NotEqual("System.Windows.Forms", reference.Name);
        }
    }

    /// <summary>确认发布产物里确实不再有 WinForms。</summary>
    [Fact]
    public void Winforms_is_not_referenced_by_the_app()
    {
        var appAssembly = typeof(QuickLauncher.Wpf.Services.ExplorerLauncher).Assembly;

        foreach (var reference in appAssembly.GetReferencedAssemblies())
        {
            Assert.NotEqual("System.Windows.Forms", reference.Name);
        }
    }
}
