// Copyright (c) 2026 DIVA XInput Bridge copyright holder.
// SPDX-License-Identifier: GPL-3.0-or-later
//
// This file is part of DIVA XInput Bridge.
// You may redistribute and/or modify this program under the GNU General
// Public License as published by the Free Software Foundation, either
// version 3 of the License, or (at your option) any later version.
// This program comes WITHOUT ANY WARRANTY. See LICENSE or
// <https://www.gnu.org/licenses/> for details.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Windows.Forms.VisualStyles;

namespace XInputBridge
{
    // Persistent native Win32 DDB backbuffer (allocated once on resize, zero per-paint 10 MB DIB churn).
    sealed class NativeBackBuffer : IDisposable
    {
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleBitmap(IntPtr hdc, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        const uint SRCCOPY = 0x00CC0020;

        IntPtr dc, bmp, oldBmp;
        int width, height;

        public IntPtr Hdc => dc;

        public bool Ensure(IntPtr hwnd, int w, int h)
        {
            if (w <= 0 || h <= 0) return false;
            if (dc != IntPtr.Zero && width == w && height == h) return true;
            Dispose();
            IntPtr screen = GetDC(hwnd);
            if (screen == IntPtr.Zero) return false;
            try
            {
                dc = CreateCompatibleDC(screen);
                if (dc == IntPtr.Zero) return false;
                bmp = CreateCompatibleBitmap(screen, w, h);
                if (bmp == IntPtr.Zero) { DeleteDC(dc); dc = IntPtr.Zero; return false; }
                oldBmp = SelectObject(dc, bmp);
                width = w;
                height = h;
                return true;
            }
            finally { ReleaseDC(hwnd, screen); }
        }

        public void Present(Graphics target, Rectangle clip) =>
            PresentAt(target, clip.X, clip.Y, clip.Width, clip.Height, clip.X, clip.Y);

        public void PresentAt(Graphics target, int dstX, int dstY, int w, int h, int srcX, int srcY)
        {
            if (dc == IntPtr.Zero || w <= 0 || h <= 0) return;
            IntPtr dst = target.GetHdc();
            try { BitBlt(dst, dstX, dstY, w, h, dc, srcX, srcY, SRCCOPY); }
            finally { target.ReleaseHdc(dst); }
        }

        public void CopyTo(NativeBackBuffer dst, Rectangle clip)
        {
            if (dc == IntPtr.Zero || dst.dc == IntPtr.Zero || clip.IsEmpty) return;
            BitBlt(dst.dc, clip.X, clip.Y, clip.Width, clip.Height, dc, clip.X, clip.Y, SRCCOPY);
        }

        public void ScrollVertical(int dy, int w, int h)
        {
            if (dc == IntPtr.Zero || dy == 0 || Math.Abs(dy) >= h) return;
            // Win32 BitBlt natively handles overlapping same-DC copies in hardware!
            if (dy > 0) BitBlt(dc, 0, 0, w, h - dy, dc, 0, dy, SRCCOPY);
            else BitBlt(dc, 0, -dy, w, h + dy, dc, 0, 0, SRCCOPY);
        }

        public void Dispose()
        {
            if (dc != IntPtr.Zero)
            {
                SelectObject(dc, oldBmp);
                if (bmp != IntPtr.Zero) DeleteObject(bmp);
                DeleteDC(dc);
                dc = bmp = oldBmp = IntPtr.Zero;
                width = height = 0;
            }
        }
    }
    static class BrushCache
    {
        static readonly Dictionary<int, SolidBrush> brushes = new Dictionary<int, SolidBrush>();
        public static SolidBrush Get(Color c)
        {
            int key = c.ToArgb();
            if (!brushes.TryGetValue(key, out var b))
            {
                b = new SolidBrush(c);
                brushes[key] = b;
            }
            return b;
        }
    }

    static class PenCache
    {
        static readonly Dictionary<long, Pen> pens = new Dictionary<long, Pen>();
        public static Pen Get(Color c, float width)
        {
            long key = ((long)c.ToArgb() << 16) | (uint)(int)Math.Round(width * 10f);
            if (!pens.TryGetValue(key, out var p))
            {
                p = new Pen(c, width);
                pens[key] = p;
            }
            return p;
        }
    }

    abstract class UiItem
    {
        internal PageModel Owner;
        internal Rectangle Bounds;
        internal int PadLeft, PadRight;
        public Font Font;
        public Color ForeColor;
        public Color BackColor;
        public bool Enabled = true;
        public string AccessibleName;

        string text = "";
        public string Text
        {
            get => text;
            set
            {
                string next = value ?? "";
                if (text == next) return;
                text = next;
                Invalidate();
            }
        }

        public void SetForeColor(Color c)
        {
            if (ForeColor == c) return;
            ForeColor = c;
            Invalidate();
        }

        public void SetEnabled(bool value)
        {
            if (Enabled == value) return;
            Enabled = value;
            Invalidate();
        }

        internal void Invalidate() => Owner?.MarkDirty(Bounds);
        internal virtual bool Interactive => false;
        internal virtual bool HitTest(Point contentPt) => Interactive && Enabled && Bounds.Contains(contentPt);
        internal abstract void Draw(Graphics g, Rectangle rect, bool hovered, bool focused);
    }

    sealed class UiLabel : UiItem
    {
        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused)
        {
            if (string.IsNullOrEmpty(Text)) return;
            TextRenderer.DrawText(g, Text, Font, rect, ForeColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
        }
    }

    sealed class UiButton : UiItem
    {
        public Color HoverColor;
        public Color DisabledColor;
        public Color ArrowColor;
        public System.Drawing.ContentAlignment TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
        public bool HasArrow;
        public Action Click;

        internal override bool Interactive => true;

        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused)
        {
            var bg = hovered && Enabled ? HoverColor : BackColor;
            g.FillRectangle(BrushCache.Get(bg), rect);
            var textRect = new Rectangle(rect.X + PadLeft, rect.Y, Math.Max(1, rect.Width - PadLeft - PadRight), rect.Height);
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping |
                (TextAlign == System.Drawing.ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : DisabledColor, flags);
            if (HasArrow)
                TextRenderer.DrawText(g, "▾", Font, rect, ArrowColor,
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping);
            if (focused) ControlPaint.DrawFocusRectangle(g, rect, ForeColor, bg);
        }
    }

    sealed class UiToggle : UiItem
    {
        bool isChecked;
        public bool Checked
        {
            get => isChecked;
            set
            {
                if (isChecked == value) return;
                isChecked = value;
                Invalidate();
            }
        }
        public Action<bool> Toggled;

        internal override bool Interactive => true;

        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused)
        {
            var state = isChecked
                ? (hovered ? CheckBoxState.CheckedHot : CheckBoxState.CheckedNormal)
                : (hovered ? CheckBoxState.UncheckedHot : CheckBoxState.UncheckedNormal);
            var glyphSize = CheckBoxRenderer.GetGlyphSize(g, state);
            int gx = rect.X + PadLeft;
            int gy = rect.Y + (rect.Height - glyphSize.Height) / 2;
            CheckBoxRenderer.DrawCheckBox(g, new Point(gx, gy), state);
            int textX = gx + glyphSize.Width + Math.Max(6, glyphSize.Width / 2);
            var textRect = new Rectangle(textX, rect.Y, Math.Max(1, rect.Right - textX), rect.Height);
            TextRenderer.DrawText(g, Text, Font, textRect, ForeColor,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
            if (focused) ControlPaint.DrawFocusRectangle(g, rect, ForeColor, BackColor);
        }
    }

    sealed class UiDropdown : UiItem
    {
        public string[] Values;
        int selectedIndex = -1;
        public int SelectedIndex
        {
            get => selectedIndex;
            set
            {
                if (selectedIndex == value) return;
                selectedIndex = value;
                Text = Values != null && value >= 0 && value < Values.Length ? Values[value] : "";
            }
        }
        public Color BorderColor;
        public Color HoverColor;
        public Color ArrowBackColor;
        public Color ArrowForeColor;
        public Action<int> Selected;
        public int BoxHeight;

        internal override bool Interactive => true;

        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused)
        {
            var bg = hovered && Enabled ? HoverColor : BackColor;
            g.FillRectangle(BrushCache.Get(bg), rect);
            int btnW = Math.Max(18, Math.Min(rect.Height, rect.Width / 4));
            var btnRect = new Rectangle(rect.Right - btnW, rect.Y + 1, btnW - 1, Math.Max(1, rect.Height - 2));
            g.FillRectangle(BrushCache.Get(ArrowBackColor), btnRect);
            g.DrawRectangle(PenCache.Get(BorderColor, 1f), rect.X, rect.Y, rect.Width - 1, rect.Height - 1);
            var textRect = new Rectangle(rect.X + 6, rect.Y, Math.Max(1, rect.Width - btnW - 8), rect.Height);
            TextRenderer.DrawText(g, Text, Font, textRect, ForeColor,
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix |
                TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping);
            int cx = btnRect.X + btnRect.Width / 2;
            int cy = btnRect.Y + btnRect.Height / 2;
            int arm = Math.Max(3, btnW / 6);
            var arrowPen = PenCache.Get(ArrowForeColor, 1.5f);
            g.DrawLine(arrowPen, cx - arm, cy - arm / 2, cx, cy + arm / 2);
            g.DrawLine(arrowPen, cx, cy + arm / 2, cx + arm, cy - arm / 2);
            if (focused) ControlPaint.DrawFocusRectangle(g, rect, ForeColor, bg);
        }
    }

    sealed class UiPadSlot : UiItem
    {
        public readonly PadView Pad;
        public UiPadSlot(PadView pad) { Pad = pad; }
        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused) { }
    }

    sealed class UiScopeSlot : UiItem
    {
        public readonly SliderScope Scope;
        public UiScopeSlot(SliderScope scope) { Scope = scope; }
        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused) { }
    }

    sealed class UiNativeSlot : UiItem
    {
        public readonly Control Native;
        public UiNativeSlot(Control native) { Native = native; }
        internal override void Draw(Graphics g, Rectangle rect, bool hovered, bool focused) { }
    }

    sealed class BandEntry
    {
        public Rectangle Initial;
        public Rectangle Bounds;
        public Color Color;
        public int Inset;
        public int Gap;
        public int[] Weights;
        public UiItem[] Cells;
    }

    // Pure C# retained page model: zero child HWNDs (except optional native TextBox on Diagnostics).
    // Caches a Format32bppPArgb viewport surface so page switches are a single BitBlt (~0.3 ms).
    sealed class PageModel : IDisposable
    {
        public Action<Snapshot> LiveInput, State, Numbers, Statistics, Packet;
        public Action LeavePage;

        internal readonly List<BandEntry> Bands = new List<BandEntry>();
        internal readonly List<UiLabel> Captions = new List<UiLabel>();
        internal readonly List<UiItem> Items = new List<UiItem>();
        internal readonly List<UiPadSlot> Pads = new List<UiPadSlot>();
        internal readonly List<UiScopeSlot> Scopes = new List<UiScopeSlot>();
        internal readonly List<UiNativeSlot> Natives = new List<UiNativeSlot>();

        internal int ContentHeight;
        internal int ScrollY;
        internal int LayoutWidth;
        internal PageCanvas Host;
        internal bool IsDisposed;

        readonly NativeBackBuffer ddb = new NativeBackBuffer();
        int cacheW, cacheH, cacheScrollY;
        Rectangle dirtyContent;
        bool fullDirty = true;

        public void AddBand(Rectangle initial, Color color, int inset, int gap, int[] weights, UiItem[] cells)
        {
            var band = new BandEntry
            {
                Initial = initial,
                Bounds = initial,
                Color = color,
                Inset = inset,
                Gap = gap,
                Weights = weights,
                Cells = cells
            };
            Bands.Add(band);
            for (int i = 0; i < cells.Length; i++)
            {
                var item = cells[i];
                item.Owner = this;
                Items.Add(item);
                if (item is UiLabel lbl) Captions.Add(lbl);
                else if (item is UiPadSlot ps)
                {
                    Pads.Add(ps);
                    ps.Pad.OnDirty = localRect => Host?.InvalidateLiveRect(this, ps.Bounds, localRect);
                }
                else if (item is UiScopeSlot ss)
                {
                    Scopes.Add(ss);
                    ss.Scope.OnDirty = localRect => Host?.InvalidateLiveRect(this, ss.Bounds, localRect);
                }
                else if (item is UiNativeSlot ns)
                {
                    Natives.Add(ns);
                }
            }
            fullDirty = true;
        }

        public bool NeedsScrollbar(int viewH) => ContentHeight > viewH;

        public int MaxScroll(int viewH) => Math.Max(0, ContentHeight - viewH);

        public void Layout(int contentWidth)
        {
            if (contentWidth <= 0 || LayoutWidth == contentWidth) return;
            LayoutWidth = contentWidth;
            for (int b = 0; b < Bands.Count; b++)
            {
                var band = Bands[b];
                var r = band.Initial;
                r.Width = Math.Max(1, contentWidth - r.X * 2 - band.Gap * 2);
                band.Bounds = r;
                int x = r.Left + band.Inset;
                int totalW = r.Width - band.Inset * 2 - band.Gap * (band.Cells.Length - 1);
                for (int i = 0; i < band.Cells.Length; i++)
                {
                    var c = band.Cells[i];
                    int w = i == band.Cells.Length - 1
                        ? r.Right - band.Inset - x
                        : (band.Weights != null && i < band.Weights.Length ? totalW * band.Weights[i] / 100 : totalW);
                    int h = c is UiButton ? band.Gap * 4 + band.Gap / 4
                        : c is UiDropdown dd ? dd.BoxHeight
                        : r.Height;
                    c.Bounds = new Rectangle(x, r.Y + (r.Height - h) / 2, Math.Max(1, w), h);
                    if (c is UiPadSlot ps) ps.Pad.SetViewport(c.Bounds.Width, c.Bounds.Height);
                    else if (c is UiScopeSlot ss) ss.Scope.SetViewport(c.Bounds.Width, c.Bounds.Height);
                    x += band.Gap + w;
                }
            }
            fullDirty = true;
        }

        internal void MarkDirty(Rectangle contentRect)
        {
            if (IsDisposed) return;
            if (!fullDirty)
                dirtyContent = dirtyContent.IsEmpty ? contentRect : Rectangle.Union(dirtyContent, contentRect);
            Host?.InvalidateContentRect(this, contentRect);
        }

        internal void ReleaseCache()
        {
            ddb.Dispose();
            cacheW = cacheH = 0;
            fullDirty = true;
            dirtyContent = Rectangle.Empty;
        }

        internal NativeBackBuffer EnsureDdb(IntPtr hwnd, int viewW, int viewH, Color bg, UiItem hovered, UiItem focused)
        {
            if (hwnd == IntPtr.Zero || viewW <= 0 || viewH <= 0) return null;
            bool resized = cacheW != viewW || cacheH != viewH;
            if (!ddb.Ensure(hwnd, viewW, viewH)) return null;
            if (resized)
            {
                cacheW = viewW;
                cacheH = viewH;
                cacheScrollY = ScrollY;
                fullDirty = true;
                dirtyContent = Rectangle.Empty;
            }

            if (!fullDirty && cacheScrollY != ScrollY)
            {
                int dy = ScrollY - cacheScrollY;
                cacheScrollY = ScrollY;
                if (Math.Abs(dy) >= viewH)
                {
                    fullDirty = true;
                    dirtyContent = Rectangle.Empty;
                }
                else
                {
                    // Hardware same-DC scroll shift: only paint the newly revealed strip!
                    ddb.ScrollVertical(dy, viewW, viewH);
                    Rectangle strip = dy > 0
                        ? new Rectangle(0, viewH - dy, viewW, dy)
                        : new Rectangle(0, 0, viewW, -dy);
                    using (var g = Graphics.FromHdc(ddb.Hdc))
                    {
                        g.SetClip(strip);
                        PaintBands(g, strip, bg, hovered, focused);
                    }
                }
            }

            if (fullDirty)
            {
                cacheScrollY = ScrollY;
                var full = new Rectangle(0, 0, viewW, viewH);
                using (var g = Graphics.FromHdc(ddb.Hdc))
                {
                    g.SetClip(full);
                    PaintBands(g, full, bg, hovered, focused);
                }
                fullDirty = false;
                dirtyContent = Rectangle.Empty;
            }
            else if (!dirtyContent.IsEmpty)
            {
                var viewRect = dirtyContent;
                viewRect.Offset(0, -ScrollY);
                viewRect = Rectangle.Intersect(viewRect, new Rectangle(0, 0, viewW, viewH));
                dirtyContent = Rectangle.Empty;
                if (!viewRect.IsEmpty)
                {
                    using (var g = Graphics.FromHdc(ddb.Hdc))
                    {
                        g.SetClip(viewRect);
                        PaintBands(g, viewRect, bg, hovered, focused);
                    }
                }
            }

            return ddb;
        }

        internal void PaintBands(Graphics g, Rectangle viewClip, Color bg, UiItem hovered, UiItem focused)
        {
            g.FillRectangle(BrushCache.Get(bg), viewClip);
            for (int b = 0; b < Bands.Count; b++)
            {
                var band = Bands[b];
                var row = band.Bounds;
                row.Offset(0, -ScrollY);
                if (!row.IntersectsWith(viewClip)) continue;
                if (band.Color != bg)
                    g.FillRectangle(BrushCache.Get(band.Color), row);
                for (int i = 0; i < band.Cells.Length; i++)
                {
                    var cell = band.Cells[i];
                    if (cell is UiPadSlot || cell is UiScopeSlot || cell is UiNativeSlot) continue;
                    var box = cell.Bounds;
                    box.Offset(0, -ScrollY);
                    if (!box.IntersectsWith(viewClip)) continue;
                    cell.Draw(g, box, ReferenceEquals(cell, hovered), ReferenceEquals(cell, focused));
                }
            }
        }

        public void Dispose()
        {
            if (IsDisposed) return;
            IsDisposed = true;
            ReleaseCache();
            for (int i = 0; i < Pads.Count; i++) Pads[i].Pad.Dispose();
            for (int i = 0; i < Scopes.Count; i++) Scopes[i].Scope.Dispose();
            for (int i = 0; i < Natives.Count; i++) Natives[i].Native.Dispose();
        }
    }

    // Single shared owner-drawn dark dropdown popup (replaces all native ComboBox HWNDs).
    sealed class DropdownPopup : IDisposable
    {
        readonly ToolStripDropDown popup;
        readonly ListBox list;
        readonly ToolStripControlHost host;
        readonly Color well, selection, ink;
        Action<int> onCommit;
        int hoveredIndex = -1;
        object activeOwner, lastClosedOwner;
        long lastClosedTick;

        public bool IsOpen => popup.Visible;

        public DropdownPopup(Color well, Color selection, Color ink, Font font)
        {
            this.well = well;
            this.selection = selection;
            this.ink = ink;
            list = new ListBox
            {
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                BackColor = well,
                ForeColor = ink,
                Font = font,
                IntegralHeight = false
            };
            list.DrawItem += (s, e) => {
                if (e.Index < 0 || e.Index >= list.Items.Count) return;
                bool sel = (e.State & DrawItemState.Selected) != 0 || e.Index == hoveredIndex;
                e.Graphics.FillRectangle(BrushCache.Get(sel ? selection : well), e.Bounds);
                var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, Math.Max(1, e.Bounds.Width - 10), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, (string)list.Items[e.Index], list.Font, r, ink,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            };
            list.MouseMove += (s, e) => {
                int idx = list.IndexFromPoint(e.Location);
                if (idx != hoveredIndex)
                {
                    hoveredIndex = idx;
                    if (idx >= 0) list.SelectedIndex = idx;
                    list.Invalidate();
                }
            };
            list.MouseUp += (s, e) => {
                if (e.Button != MouseButtons.Left) return;
                int idx = list.IndexFromPoint(e.Location);
                if (idx >= 0) Commit(idx);
            };
            list.KeyDown += (s, e) => {
                if (e.KeyCode == Keys.Enter) { Commit(list.SelectedIndex); e.Handled = true; }
                else if (e.KeyCode == Keys.Escape) { popup.Close(); e.Handled = true; }
            };
            host = new ToolStripControlHost(list) { Padding = Padding.Empty, Margin = Padding.Empty, AutoSize = false };
            popup = new ToolStripDropDown { Padding = new Padding(1), BackColor = selection, AutoClose = true };
            popup.Closed += (s, e) => {
                lastClosedOwner = activeOwner;
                lastClosedTick = Stopwatch.GetTimestamp();
                activeOwner = null;
            };
            popup.Items.Add(host);
        }

        void Commit(int idx)
        {
            var cb = onCommit;
            onCommit = null;
            activeOwner = null;
            lastClosedOwner = null;
            popup.Close();
            if (idx >= 0 && cb != null) cb(idx);
        }

        public void Show(object owner, Control anchor, Rectangle rect, string[] values, int selected, Font font, int itemHeight, Action<int> commit)
        {
            // Clicking the same trigger while open closes via AutoClose right before MouseDown arrives.
            // Suppress immediate reopen so clicking an open dropdown toggles it closed cleanly.
            if (ReferenceEquals(owner, lastClosedOwner) &&
                (Stopwatch.GetTimestamp() - lastClosedTick) * 1000.0 / Stopwatch.Frequency < 250.0)
            {
                lastClosedOwner = null;
                return;
            }
            if (popup.Visible && ReferenceEquals(owner, activeOwner))
            {
                popup.Close();
                return;
            }
            activeOwner = owner;
            lastClosedOwner = null;
            onCommit = commit;
            hoveredIndex = selected;
            list.Font = font;
            list.ItemHeight = itemHeight;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                if (values != null) list.Items.AddRange(values);
                if (selected >= 0 && selected < list.Items.Count) list.SelectedIndex = selected;
            }
            finally { list.EndUpdate(); }
            int visible = Math.Max(1, Math.Min(12, list.Items.Count));
            int h = visible * itemHeight + 4;
            host.Size = new Size(Math.Max(60, rect.Width), h);
            list.Size = host.Size;
            popup.Show(anchor, new Point(rect.Left, rect.Bottom));
            list.Focus();
        }

        public void Close() { activeOwner = null; lastClosedOwner = null; popup.Close(); }

        public void Dispose()
        {
            popup.Dispose();
            list.Dispose();
        }
    }

    // Single double-buffered viewport that renders ALL 7 pages with zero HWND swaps.
    sealed class PageCanvas : Control
    {
        readonly Color bg, scrollTrack, scrollThumb, scrollThumbHot;
        readonly ToolTip tips = new ToolTip();
        readonly NativeBackBuffer back = new NativeBackBuffer();
        PageModel active;
        UiItem hovered, focused;
        UiLabel tipLabel;
        int scrollBarWidth;
        bool draggingThumb, hoverThumb;
        bool suppressInvalidate;
        int dragStartY, dragStartScroll;
        double currentScrollY, targetScrollY;
        long lastScrollTick;
        bool smoothScrolling;
        public Action<UiDropdown, Rectangle> OpenDropdown;
        public Action UserActivity;

        public PageCanvas(Color bg, Color track, Color thumb, Color thumbHot, int scrollWidth)
        {
            this.bg = bg;
            scrollTrack = track;
            scrollThumb = thumb;
            scrollThumbHot = thumbHot;
            scrollBarWidth = scrollWidth;
            Dock = DockStyle.Fill;
            BackColor = bg;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Selectable, true);
        }

        public PageModel ActivePage => active;
        public bool IsSmoothScrolling => smoothScrolling;

        public void SetPage(PageModel next, Action beforePresent = null)
        {
            if (ReferenceEquals(active, next)) return;
            var prev = active;
            if (prev != null)
            {
                for (int i = 0; i < prev.Natives.Count; i++)
                {
                    var n = prev.Natives[i].Native;
                    if (n.Visible) n.Hide();
                }
            }
            hovered = null;
            focused = null;
            tipLabel = null;
            draggingThumb = false;
            smoothScrolling = false;
            active = next;
            suppressInvalidate = true;
            try
            {
                if (active != null)
                {
                    active.Host = this;
                    currentScrollY = targetScrollY = active.ScrollY;
                    RelayoutActive();
                    SyncNativeControls();
                }
                beforePresent?.Invoke();
            }
            finally { suppressInvalidate = false; }
            Invalidate();
        }

        public void PrewarmPage(PageModel page)
        {
            if (page == null || page.IsDisposed || !IsHandleCreated || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            page.Host = this;
            int cw = ContentViewportWidth(page);
            page.Layout(cw);
            page.EnsureDdb(Handle, cw, ClientSize.Height, bg, null, null);
        }

        int ContentViewportWidth(PageModel p) =>
            p != null && p.NeedsScrollbar(ClientSize.Height) ? Math.Max(1, ClientSize.Width - scrollBarWidth) : ClientSize.Width;

        public void RelayoutActive()
        {
            if (active == null || ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            int cw = ContentViewportWidth(active);
            active.Layout(cw);
            int max = active.MaxScroll(ClientSize.Height);
            if (active.ScrollY > max) active.ScrollY = max;
            if (targetScrollY > max) targetScrollY = max;
            SyncNativeControls();
        }

        void SyncNativeControls()
        {
            if (active == null) return;
            for (int i = 0; i < active.Natives.Count; i++)
            {
                var ns = active.Natives[i];
                var n = ns.Native;
                if (n.Parent != this) Controls.Add(n);
                var r = ns.Bounds;
                r.Offset(0, -active.ScrollY);
                if (n.Bounds != r) n.Bounds = r;
                if (!n.Visible) n.Show();
            }
        }

        public void SetScrollImmediate(int y, bool flush = false)
        {
            if (active == null) return;
            int clamped = Math.Max(0, Math.Min(active.MaxScroll(ClientSize.Height), y));
            currentScrollY = targetScrollY = clamped;
            smoothScrolling = false;
            if (active.ScrollY == clamped) return;
            active.ScrollY = clamped;
            SyncNativeControls();
            Invalidate();
            if (flush) Update();
        }

        // Time-based smooth 120 Hz scrolling step (frame-rate independent, zero WM_PAINT starvation).
        public bool StepSmoothScroll()
        {
            if (!smoothScrolling || active == null) return false;
            long now = Stopwatch.GetTimestamp();
            double dt = lastScrollTick == 0 ? 0.0083 : (now - lastScrollTick) / (double)Stopwatch.Frequency;
            lastScrollTick = now;
            if (dt < 0.001) dt = 0.001;
            else if (dt > 0.05) dt = 0.05;

            double diff = targetScrollY - currentScrollY;
            if (Math.Abs(diff) < 0.75)
            {
                currentScrollY = targetScrollY;
                smoothScrolling = false;
            }
            else
            {
                // Snappy exponential decay (~90 ms settle, matches Steam/Chrome wheel inertia).
                double alpha = 1.0 - Math.Exp(-24.0 * dt);
                currentScrollY += diff * alpha;
            }

            int nextY = (int)Math.Round(currentScrollY);
            if (nextY != active.ScrollY)
            {
                active.ScrollY = nextY;
                SyncNativeControls();
                Invalidate();
                Update();
            }
            return smoothScrolling;
        }

        public void HandleWheel(int delta)
        {
            if (active == null || !active.NeedsScrollbar(ClientSize.Height)) return;
            int max = active.MaxScroll(ClientSize.Height);
            double step = Math.Max(72.0, ClientSize.Height * 0.14);
            if (!smoothScrolling)
            {
                currentScrollY = active.ScrollY;
                targetScrollY = active.ScrollY;
                lastScrollTick = Stopwatch.GetTimestamp() - Stopwatch.Frequency / 120;
            }
            targetScrollY = Math.Max(0.0, Math.Min(max, targetScrollY - (delta / 120.0) * step));
            if (hovered != null)
            {
                var old = hovered;
                hovered = null;
                old.Invalidate();
                Cursor = Cursors.Default;
            }
            smoothScrolling = true;
            // Start high-rate clock AFTER smoothScrolling=true, and step immediately for 0-ms first-frame response!
            UserActivity?.Invoke();
            StepSmoothScroll();
        }

        internal void InvalidateContentRect(PageModel page, Rectangle contentRect)
        {
            if (suppressInvalidate || !ReferenceEquals(page, active) || !IsHandleCreated) return;
            var r = contentRect;
            r.Offset(0, -active.ScrollY);
            r = Rectangle.Intersect(r, new Rectangle(0, 0, ContentViewportWidth(active), ClientSize.Height));
            if (!r.IsEmpty) Invalidate(r);
        }

        internal void InvalidateLiveRect(PageModel page, Rectangle slotBounds, Rectangle localRect)
        {
            if (suppressInvalidate || !ReferenceEquals(page, active) || !IsHandleCreated) return;
            var r = localRect;
            r.Offset(slotBounds.X, slotBounds.Y - active.ScrollY);
            r = Rectangle.Intersect(r, new Rectangle(0, 0, ContentViewportWidth(active), ClientSize.Height));
            if (!r.IsEmpty) Invalidate(r);
        }

        Rectangle ThumbRect()
        {
            if (active == null || !active.NeedsScrollbar(ClientSize.Height)) return Rectangle.Empty;
            int h = ClientSize.Height;
            int max = active.MaxScroll(h);
            int thumbH = Math.Max(36, (int)((long)h * h / active.ContentHeight));
            int trackRange = Math.Max(1, h - thumbH);
            int thumbY = max == 0 ? 0 : (int)((long)active.ScrollY * trackRange / max);
            int margin = Math.Max(2, scrollBarWidth / 5);
            return new Rectangle(ClientSize.Width - scrollBarWidth + margin, thumbY + 2,
                Math.Max(4, scrollBarWidth - margin * 2), Math.Max(20, thumbH - 4));
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            RelayoutActive();
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs pevent)
        {
            // Fully painted in OnPaint to avoid double-fill flicker.
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var clip = Rectangle.Intersect(e.ClipRectangle, ClientRectangle);
            if (clip.IsEmpty) return;
            if (active == null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
            {
                e.Graphics.FillRectangle(BrushCache.Get(bg), clip);
                return;
            }
            int cw = ContentViewportWidth(active);
            active.Layout(cw);

            if (IsHandleCreated && back.Ensure(Handle, ClientSize.Width, ClientSize.Height))
            {
                var contentClip = Rectangle.Intersect(clip, new Rectangle(0, 0, cw, ClientSize.Height));
                bool hasLiveOverlap = false;
                for (int i = 0; i < active.Pads.Count && !hasLiveOverlap; i++)
                {
                    var r = active.Pads[i].Bounds; r.Offset(0, -active.ScrollY);
                    if (r.IntersectsWith(clip)) hasLiveOverlap = true;
                }
                for (int i = 0; i < active.Scopes.Count && !hasLiveOverlap; i++)
                {
                    var r = active.Scopes[i].Bounds; r.Offset(0, -active.ScrollY);
                    if (r.IntersectsWith(clip)) hasLiveOverlap = true;
                }
                bool hasScrollOverlap = active.NeedsScrollbar(ClientSize.Height) &&
                    clip.IntersectsWith(new Rectangle(cw, 0, scrollBarWidth, ClientSize.Height));

                var pageDdb = active.EnsureDdb(Handle, cw, ClientSize.Height, bg, hovered, focused);

                // Fast path: static page with no live/scrollbar overlap -> 1 single BitBlt directly to screen!
                if (pageDdb != null && !hasLiveOverlap && !hasScrollOverlap)
                {
                    pageDdb.Present(e.Graphics, contentClip);
                    return;
                }

                // Composited path: copy cached static DDB into persistent backbuffer, overlay live widgets + scrollbar, 1 atomic BitBlt!
                if (pageDdb != null && !contentClip.IsEmpty)
                    pageDdb.CopyTo(back, contentClip);

                using (var g = Graphics.FromHdc(back.Hdc))
                {
                    g.SetClip(clip);
                    if (pageDdb == null && !contentClip.IsEmpty)
                        active.PaintBands(g, contentClip, bg, hovered, focused);
                    RenderOverlays(g, clip, cw);
                }
                back.Present(e.Graphics, clip);
            }
            else
            {
                var contentClip = Rectangle.Intersect(clip, new Rectangle(0, 0, cw, ClientSize.Height));
                if (!contentClip.IsEmpty) active.PaintBands(e.Graphics, contentClip, bg, hovered, focused);
                RenderOverlays(e.Graphics, clip, cw);
            }
        }

        void RenderOverlays(Graphics g, Rectangle clipRect, int cw)
        {
            IntPtr hostHwnd = IsHandleCreated ? Handle : IntPtr.Zero;
            for (int i = 0; i < active.Pads.Count; i++)
            {
                var ps = active.Pads[i];
                var r = ps.Bounds;
                r.Offset(0, -active.ScrollY);
                var clip = Rectangle.Intersect(clipRect, r);
                if (clip.IsEmpty) continue;
                var saved = g.Save();
                g.SetClip(clip);
                g.TranslateTransform(r.X, r.Y);
                var localClip = clip;
                localClip.Offset(-r.X, -r.Y);
                ps.Pad.Render(g, localClip, hostHwnd, r.X, r.Y);
                g.Restore(saved);
            }
            for (int i = 0; i < active.Scopes.Count; i++)
            {
                var ss = active.Scopes[i];
                var r = ss.Bounds;
                r.Offset(0, -active.ScrollY);
                var clip = Rectangle.Intersect(clipRect, r);
                if (clip.IsEmpty) continue;
                var saved = g.Save();
                g.SetClip(clip);
                g.TranslateTransform(r.X, r.Y);
                var localClip = clip;
                localClip.Offset(-r.X, -r.Y);
                ss.Scope.Render(g, localClip, hostHwnd, r.X, r.Y);
                g.Restore(saved);
            }
            if (active.NeedsScrollbar(ClientSize.Height))
            {
                var bar = new Rectangle(cw, 0, scrollBarWidth, ClientSize.Height);
                if (clipRect.IntersectsWith(bar))
                {
                    g.FillRectangle(BrushCache.Get(scrollTrack), bar);
                    var thumb = ThumbRect();
                    g.FillRectangle(BrushCache.Get(draggingThumb || hoverThumb ? scrollThumbHot : scrollThumb), thumb);
                }
            }
        }

        UiItem HitItem(Point clientPt)
        {
            if (active == null || clientPt.X >= ContentViewportWidth(active)) return null;
            var pt = new Point(clientPt.X, clientPt.Y + active.ScrollY);
            for (int i = active.Items.Count - 1; i >= 0; i--)
                if (active.Items[i].HitTest(pt)) return active.Items[i];
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (active == null) return;
            if (draggingThumb)
            {
                int h = ClientSize.Height;
                int max = active.MaxScroll(h);
                int thumbH = Math.Max(36, (int)((long)h * h / active.ContentHeight));
                int trackRange = Math.Max(1, h - thumbH);
                int newY = dragStartScroll + (int)((long)(e.Y - dragStartY) * max / trackRange);
                SetScrollImmediate(newY, true);
                return;
            }
            bool onBar = active.NeedsScrollbar(ClientSize.Height) && e.X >= ContentViewportWidth(active);
            bool nowHoverThumb = onBar && ThumbRect().Contains(e.Location);
            if (nowHoverThumb != hoverThumb)
            {
                hoverThumb = nowHoverThumb;
                Invalidate(new Rectangle(ContentViewportWidth(active), 0, scrollBarWidth, ClientSize.Height));
            }
            var hit = onBar ? null : HitItem(e.Location);
            if (!ReferenceEquals(hit, hovered))
            {
                var old = hovered;
                hovered = hit;
                old?.Invalidate();
                hovered?.Invalidate();
                Cursor = hovered != null ? Cursors.Hand : Cursors.Default;
            }
            // Tooltip for clipped labels
            if (!onBar && hit == null)
            {
                var pt = new Point(e.X, e.Y + active.ScrollY);
                UiLabel found = null;
                for (int i = 0; i < active.Captions.Count; i++)
                    if (active.Captions[i].Bounds.Contains(pt)) { found = active.Captions[i]; break; }
                if (!ReferenceEquals(found, tipLabel))
                {
                    tipLabel = found;
                    if (found != null)
                    {
                        var size = TextRenderer.MeasureText(found.Text, found.Font, new Size(found.Bounds.Width, int.MaxValue),
                            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                        tips.SetToolTip(this, size.Height > found.Bounds.Height || size.Width > found.Bounds.Width ? found.Text : null);
                    }
                    else tips.SetToolTip(this, null);
                }
            }
            else if (tipLabel != null)
            {
                tipLabel = null;
                tips.SetToolTip(this, null);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hovered != null)
            {
                var old = hovered;
                hovered = null;
                old.Invalidate();
                Cursor = Cursors.Default;
            }
            if (hoverThumb)
            {
                hoverThumb = false;
                if (active != null && active.NeedsScrollbar(ClientSize.Height))
                    Invalidate(new Rectangle(ContentViewportWidth(active), 0, scrollBarWidth, ClientSize.Height));
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || active == null) return;
            Focus();
            UserActivity?.Invoke();
            if (active.NeedsScrollbar(ClientSize.Height) && e.X >= ContentViewportWidth(active))
            {
                var thumb = ThumbRect();
                if (thumb.Contains(e.Location))
                {
                    draggingThumb = true;
                    dragStartY = e.Y;
                    dragStartScroll = active.ScrollY;
                    Capture = true;
                    Invalidate(new Rectangle(ContentViewportWidth(active), 0, scrollBarWidth, ClientSize.Height));
                }
                else
                {
                    int delta = e.Y < thumb.Top ? -ClientSize.Height * 3 / 4 : ClientSize.Height * 3 / 4;
                    SetScrollImmediate(active.ScrollY + delta);
                }
                return;
            }
            var hit = HitItem(e.Location);
            if (!ReferenceEquals(hit, focused))
            {
                var old = focused;
                focused = hit;
                old?.Invalidate();
                focused?.Invalidate();
            }
            if (hit != null) ActivateItem(hit);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (draggingThumb)
            {
                draggingThumb = false;
                Capture = false;
                if (active != null && active.NeedsScrollbar(ClientSize.Height))
                    Invalidate(new Rectangle(ContentViewportWidth(active), 0, scrollBarWidth, ClientSize.Height));
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            HandleWheel(e.Delta);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (active == null) return;
            if (e.KeyCode == Keys.PageDown) { SetScrollImmediate(active.ScrollY + ClientSize.Height * 3 / 4); e.Handled = true; }
            else if (e.KeyCode == Keys.PageUp) { SetScrollImmediate(active.ScrollY - ClientSize.Height * 3 / 4); e.Handled = true; }
            else if (focused != null && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space ||
                ((focused is UiDropdown || (focused is UiButton b && b.HasArrow)) && (e.KeyCode == Keys.Down || e.KeyCode == Keys.F4))))
            {
                ActivateItem(focused);
                e.Handled = true;
            }
        }

        void ActivateItem(UiItem item)
        {
            if (item is UiButton btn) btn.Click?.Invoke();
            else if (item is UiToggle tgl)
            {
                tgl.Checked = !tgl.Checked;
                tgl.Toggled?.Invoke(tgl.Checked);
            }
            else if (item is UiDropdown dd)
            {
                var r = dd.Bounds;
                r.Offset(0, -active.ScrollY);
                OpenDropdown?.Invoke(dd, r);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                back.Dispose();
                tips.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    // Zero-HWND persistent-DDB Steam-style sidebar: instant MouseDown navigation, zero flicker.
    sealed class SidebarSurface : Control
    {
        readonly Color sideBg, selectionBg, hoverBg, ink, blue, muted;
        readonly NativeBackBuffer back = new NativeBackBuffer();
        Font bodyFont, boldFont;
        string appTitle = "DIVA  /  XInput";
        string group0 = "", group1 = "";
        string[] navTitles = Array.Empty<string>();
        Rectangle[] navRects = new Rectangle[7];
        Rectangle titleRect, group0Rect, group1Rect, statusRect;
        string statusText = "";
        Color statusColor;
        int selectedIndex;
        int hoverIndex = -1;
        int padLeft;
        public Action<int> OnSelect;

        public SidebarSurface(Color side, Color selection, Color hover, Color ink, Color blue, Color muted)
        {
            sideBg = side;
            selectionBg = selection;
            hoverBg = hover;
            this.ink = ink;
            this.blue = blue;
            this.muted = muted;
            statusColor = muted;
            Dock = DockStyle.Left;
            BackColor = side;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        }

        public void Configure(Font body, Font bold, string g0, string g1, string[] titles, Func<int, int> d)
        {
            bodyFont = body;
            boldFont = bold;
            group0 = g0;
            group1 = g1;
            navTitles = titles;
            padLeft = d(9);
            titleRect = new Rectangle(d(22), d(14), d(166), d(36));
            int y = 63;
            for (int i = 0; i < 7; i++)
            {
                if (i == 0) { group0Rect = new Rectangle(d(22), d(y), d(150), d(33)); y += 35; }
                else if (i == 4) { group1Rect = new Rectangle(d(22), d(y), d(150), d(33)); y += 35; }
                navRects[i] = new Rectangle(d(10), d(y), d(178), d(41));
                y += 43 + (i == 3 ? 14 : 0);
            }
            statusRect = new Rectangle(d(22), d(y + 24), d(168), d(37));
            Invalidate();
        }

        public int SelectedIndex
        {
            get => selectedIndex;
            set
            {
                if (selectedIndex == value) return;
                int old = selectedIndex;
                selectedIndex = value;
                if (old >= 0 && old < navRects.Length) Invalidate(navRects[old]);
                if (value >= 0 && value < navRects.Length) Invalidate(navRects[value]);
            }
        }

        public void SetStatus(string text, Color color)
        {
            if (statusText == text && statusColor == color) return;
            statusText = text;
            statusColor = color;
            Invalidate(statusRect);
        }

        internal string[] NavTitles => navTitles;
        internal Rectangle[] NavRects => navRects;
        internal int NavPadLeft => padLeft;
        internal Font BodyFont => bodyFont;

        protected override void OnPaintBackground(PaintEventArgs pevent) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            var clip = Rectangle.Intersect(e.ClipRectangle, ClientRectangle);
            if (clip.IsEmpty) return;
            if (IsHandleCreated && back.Ensure(Handle, ClientSize.Width, ClientSize.Height))
            {
                using (var g = Graphics.FromHdc(back.Hdc))
                {
                    g.SetClip(clip);
                    RenderSidebar(g, clip);
                }
                back.Present(e.Graphics, clip);
            }
            else
            {
                RenderSidebar(e.Graphics, clip);
            }
        }

        void RenderSidebar(Graphics g, Rectangle clip)
        {
            g.FillRectangle(BrushCache.Get(sideBg), clip);
            if (bodyFont == null || boldFont == null) return;
            const TextFormatFlags leftFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter |
                TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            if (clip.IntersectsWith(titleRect))
                TextRenderer.DrawText(g, appTitle, boldFont, titleRect, ink, leftFlags);
            if (clip.IntersectsWith(group0Rect))
                TextRenderer.DrawText(g, group0, bodyFont, group0Rect, muted, leftFlags);
            if (clip.IntersectsWith(group1Rect))
                TextRenderer.DrawText(g, group1, bodyFont, group1Rect, muted, leftFlags);
            for (int i = 0; i < navTitles.Length && i < navRects.Length; i++)
            {
                var r = navRects[i];
                if (!clip.IntersectsWith(r)) continue;
                bool active = i == selectedIndex;
                bool hov = i == hoverIndex;
                var bg = hov ? hoverBg : active ? selectionBg : sideBg;
                if (bg != sideBg) g.FillRectangle(BrushCache.Get(bg), r);
                var tr = new Rectangle(r.X + padLeft, r.Y, Math.Max(1, r.Width - padLeft), r.Height);
                TextRenderer.DrawText(g, navTitles[i], active ? boldFont : bodyFont, tr, active ? blue : ink, leftFlags);
            }
            if (clip.IntersectsWith(statusRect) && !string.IsNullOrEmpty(statusText))
                TextRenderer.DrawText(g, statusText, bodyFont, statusRect, statusColor, leftFlags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) back.Dispose();
            base.Dispose(disposing);
        }

        int HitNav(Point p)
        {
            for (int i = 0; i < navRects.Length; i++)
                if (navRects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = HitNav(e.Location);
            if (idx != hoverIndex)
            {
                int old = hoverIndex;
                hoverIndex = idx;
                if (old >= 0) Invalidate(navRects[old]);
                if (idx >= 0) Invalidate(navRects[idx]);
                Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverIndex >= 0)
            {
                int old = hoverIndex;
                hoverIndex = -1;
                Invalidate(navRects[old]);
                Cursor = Cursors.Default;
            }
        }

        // Steam-like instant response: switch pages immediately on MouseDown!
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int idx = HitNav(e.Location);
            if (idx >= 0) OnSelect?.Invoke(idx);
        }
    }
}
