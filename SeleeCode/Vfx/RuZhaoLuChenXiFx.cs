using Godot;
using MegaCrit.Sts2.Core.TestSupport;

namespace Selee.SeleeCode.Vfx;

/// <summary>
/// Entry point for the "如朝露，消散于晨曦" presentation. Keeps at most one screen overlay alive so
/// repeated plays (the card re-plays itself when it kills something) reuse the same darkened
/// background instead of stacking full-screen rectangles.
///
/// Every entry point is a no-op outside a live combat (test mode, solver simulation).
/// </summary>
internal static class RuZhaoLuChenXiFx
{
    private static RuZhaoLuChenXiScreenFx? _screen;

    /// <summary>Darkens the screen and starts the theme line. Null when no animation should run.</summary>
    public static RuZhaoLuChenXiScreenFx? Begin()
    {
        if (TestMode.IsOn) return null;

        if (_screen == null || !GodotObject.IsInstanceValid(_screen) || !_screen.IsInsideTree())
        {
            _screen = RuZhaoLuChenXiScreenFx.Create();
            if (_screen == null) return null;
        }

        _screen.BeginIntro();
        return _screen;
    }
}
