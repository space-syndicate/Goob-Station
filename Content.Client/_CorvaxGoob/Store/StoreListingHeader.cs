// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._CorvaxGoob.Store;

/// <summary>
/// A row where the first child only gets the width that the others leave, so that a long name wraps before the price.
/// </summary>
public sealed class StoreListingHeader : Container
{
    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        var size = Vector2.Zero;

        for (var i = ChildCount - 1; i >= 0; i--)
        {
            var child = GetChild(i);
            child.Measure(availableSize with { X = Math.Max(0, availableSize.X - size.X) });
            size = new Vector2(size.X + child.DesiredSize.X, Math.Max(size.Y, child.DesiredSize.Y));
        }

        return size;
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        var right = finalSize.X;

        for (var i = ChildCount - 1; i >= 0; i--)
        {
            var child = GetChild(i);
            var left = i == 0 ? 0 : Math.Max(0, right - child.DesiredSize.X);
            child.Arrange(new UIBox2(left, 0, right, finalSize.Y));
            right = left;
        }

        return finalSize;
    }
}
