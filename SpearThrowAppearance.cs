using System;

namespace SecondaryAttacks;

/// <summary>Local presentation hooks for copied spear throws. Zero selects the original, null keeps the equipped look.</summary>
public static class SpearThrowAppearance
{
    internal static Func<Player, ItemDrop.ItemData, int?>? CapturePreview { get; private set; }
    internal static Func<long, bool>? ShowOriginal { get; private set; }

    public static Action Register(Func<Player, ItemDrop.ItemData, int?> capturePreview, Func<long, bool> showOriginal)
    {
        if (capturePreview == null) throw new ArgumentNullException(nameof(capturePreview));
        if (showOriginal == null) throw new ArgumentNullException(nameof(showOriginal));
        if (CapturePreview != null) throw new InvalidOperationException("A spear appearance provider is already registered");
        CapturePreview = capturePreview;
        ShowOriginal = showOriginal;
        bool registered = true;
        return () =>
        {
            if (!registered) return;
            registered = false;
            CapturePreview = null;
            ShowOriginal = null;
        };
    }

    /// <summary>True inside emission of a copied throw handled by SecondaryAttacks.</summary>
    public static bool IsCopiedThrow(Attack attack) => CopiedThrowProjectileVisualSystem.IsActiveBurst(attack);
}
