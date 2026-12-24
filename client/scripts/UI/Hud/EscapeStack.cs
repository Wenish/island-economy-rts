using Godot;

namespace IslandEconomyRTS.Client.UI;

/// <summary>Layers that Esc closes, top first (design README rule 6: tooltip, menu, tool, window, then the match
/// menu). Lower value = closed earlier.</summary>
public enum EscLayer
{
    /// <summary>Open tooltips and cursor hints.</summary>
    Tooltip = 0,
    /// <summary>Popups and menus: stock dropdown, settlement list, row menus, chat input, large map.</summary>
    Popup = 1,
    /// <summary>Active tools (build placement, road, demolish). The build tool handles its own Esc, register only
    /// tools that do not.</summary>
    Tool = 2,
    /// <summary>Windows (Economy, Fleet, Diplomacy, Events, cargo, trader). The most recently opened closes first.</summary>
    Window = 3,
}

/// <summary>Esc layering service of the HUD (<see cref="Hud.Escape"/>). Views register what they open, and
/// <c>MatchControls</c> asks the stack to close the top layer before it opens the match menu:
/// <code>
/// hud.Escape.Register(EscLayer.Popup, () => _popup.IsOpen, _popup.Close);  // any open/close pair
/// hud.Escape.RegisterWindow(myWindow, myWindow.Close);                      // windows: recency is tracked
/// </code>
/// <see cref="CloseTop"/> closes exactly one thing: the open entry with the lowest layer, inside a layer the most
/// recently opened (windows) or the most recently registered. Registrations live as long as the HUD; dispose the
/// returned handle to remove one earlier.</summary>
public sealed class EscapeStack
{
    private sealed class Entry
    {
        public required EscLayer Layer;
        public required Func<bool> IsOpen;
        public required Action Close;
        public Control? Window;
        public long Order;
        public bool Removed;
    }

    private readonly List<Entry> _entries = new();
    private long _counter;

    /// <summary>Registers an open/close pair on <paramref name="layer"/>. Returns a handle that unregisters it.</summary>
    public IDisposable Register(EscLayer layer, Func<bool> isOpen, Action close)
    {
        var e = new Entry { Layer = layer, IsOpen = isOpen, Close = close, Order = ++_counter };
        _entries.Add(e);
        return new Handle(() => { e.Removed = true; _entries.Remove(e); });
    }

    /// <summary>Registers a window: open when visible, the most recently shown window closes first.</summary>
    public IDisposable RegisterWindow(Control window, Action close)
    {
        var e = new Entry { Layer = EscLayer.Window, IsOpen = () => GodotObject.IsInstanceValid(window) && window.Visible, Close = close, Window = window, Order = ++_counter };
        _entries.Add(e);
        window.VisibilityChanged += () =>
        {
            if (!e.Removed && GodotObject.IsInstanceValid(window) && window.Visible) e.Order = ++_counter;
        };
        return new Handle(() => { e.Removed = true; _entries.Remove(e); });
    }

    /// <summary>The player brought <paramref name="window"/> to the front: it closes first now.</summary>
    public void Raise(Control window)
    {
        foreach (var e in _entries)
            if (e.Window == window) e.Order = ++_counter;
    }

    /// <summary>True when anything on <paramref name="upTo"/> or a higher layer is open.</summary>
    public bool AnyOpen(EscLayer upTo = EscLayer.Window) => Top(upTo) is not null;

    /// <summary>Closes the top open entry whose layer is at most <paramref name="upTo"/>. Returns false when nothing
    /// was open (then the caller opens the match menu).</summary>
    public bool CloseTop(EscLayer upTo = EscLayer.Window)
    {
        if (Top(upTo) is not { } top) return false;
        top.Close();
        return true;
    }

    private Entry? Top(EscLayer upTo)
    {
        Entry? best = null;
        foreach (var e in _entries)
        {
            if (e.Layer > upTo || !e.IsOpen()) continue;
            if (best is null || e.Layer < best.Layer || (e.Layer == best.Layer && e.Order > best.Order)) best = e;
        }
        return best;
    }

    private sealed class Handle(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose()
        {
            _dispose?.Invoke();
            _dispose = null;
        }
    }
}
