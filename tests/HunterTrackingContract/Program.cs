using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using HarmonyLib;
using SecondaryAttacks;

internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private const string HunterOwner = "Dreanegade.Hunter_Legacy";
    private static int _checks;

    private static int Main(string[] args)
    {
        if (args.Length != 4 && args.Length != 5) throw new ArgumentException("Expected Hunter_Legacy.dll, original Managed, BepInEx core, mode, optional merged SecondaryAttacks.dll.");
        string[] directories = { args[1], args[2], Path.GetDirectoryName(args[0])!, args.Length == 5 ? Path.GetDirectoryName(args[4])! : "" };
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string? path = directories.Select(d => Path.Combine(d, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
            return path == null ? null : Assembly.LoadFrom(path);
        };
        try { Run(args); return 0; }
        catch (Exception e) { System.Console.Error.WriteLine(e); return 1; }
    }

    // No animation IDs are used by these tests; Unity native hashing is unavailable
    // in a standalone Mono process. This boundary stub does not touch DLL files.
    private static bool AnimationHash(string __0, ref int __result)
    {
        __result = __0.GetHashCode();
        return false;
    }

    private static void Noop() { }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string[] args)
    {
        if (args.Length == 5)
            Contract.ValidatorType = Assembly.LoadFrom(args[4]).GetType("SecondaryAttacks.HunterLegacyTrackingContract", true)!;
        Assembly hunter = Assembly.LoadFrom(args[0]);
        if (args[3] == "reject")
        {
            bool rejected = false;
            try { Contract.Validate(hunter); }
            catch (NotSupportedException) { rejected = true; }
            Check(rejected, "changed tracking contract rejected");
            Report(args[3]);
            return;
        }
        Contract contract = Contract.Validate(hunter);
        Check(contract.CloneSourcesField.IsPrivate && contract.CloneSourcesField.IsStatic && contract.CloneSourcesField.IsInitOnly,
            "original private readonly tracking field preserved");
        Check(!contract.IsActive(out _), "no registrations means cleanup unavailable");
        if (args[3] == "accept") { Report(args[3]); return; }

        Harmony boundary = new("HunterTracking.Tests.NativeBoundary");
        Type animator = Assembly.Load("UnityEngine.AnimationModule").GetType("UnityEngine.Animator", true)!;
        boundary.Patch(animator.GetMethod("StringToHash", All), prefix: new HarmonyMethod(typeof(Program), nameof(AnimationHash)));
        Type ammo = hunter.GetType("Hunter_Legacy.AmmoUsageOverride", true)!;
        Type clonePatch = ammo.GetNestedType("Attack_Clone_Patch", All)!;
        Type startPatch = ammo.GetNestedType("Attack_Start_Patch", All)!;
        Type stopPatch = ammo.GetNestedType("Attack_Stop_Patch", All)!;
        MethodInfo cloneCallback = clonePatch.GetMethod("Postfix", All)!;
        MethodInfo startCallback = startPatch.GetMethod("Prefix", All)!;
        MethodInfo stopCallback = stopPatch.GetMethod("Postfix", All)!;
        MethodInfo gameClone = typeof(Attack).GetMethod("Clone", All)!;
        MethodInfo gameStart = typeof(Attack).GetMethod("Start", All)!;
        MethodInfo gameStop = typeof(Attack).GetMethod("Stop", All)!;
        Harmony owner = new(HunterOwner);
        Harmony wrongOwner = new("HunterTracking.Tests.WrongOwner");

        try
        {
            wrongOwner.CreateClassProcessor(clonePatch).Patch();
            wrongOwner.CreateClassProcessor(startPatch).Patch();
            wrongOwner.CreateClassProcessor(stopPatch).Patch();
            Check(!contract.IsActive(out _), "same callbacks under a different owner are rejected");
        }
        finally { wrongOwner.UnpatchSelf(); }

        foreach (bool reverse in new[] { false, true })
        {
            try
            {
                Type[] order = reverse ? new[] { stopPatch, startPatch, clonePatch } : new[] { clonePatch, startPatch, stopPatch };
                for (int i = 0; i < order.Length; i++)
                {
                    owner.CreateClassProcessor(order[i]).Patch();
                    Check(contract.IsActive(out _) == (i == 2), "complete registration required in order " + reverse + " step " + i);
                }
                MethodInfo[] targets = { gameClone, gameStart, gameStop };
                MethodInfo[] callbacks = { cloneCallback, startCallback, stopCallback };
                Type[] classes = { clonePatch, startPatch, stopPatch };
                for (int i = 0; i < callbacks.Length; i++)
                {
                    owner.Unpatch(targets[i], callbacks[i]);
                    Check(!contract.IsActive(out _), "removing " + targets[i].Name + " invalidates cached contract");
                    owner.CreateClassProcessor(classes[i]).Patch();
                    Check(contract.IsActive(out _), "restored complete registrations recognized");
                }
                wrongOwner.Patch(gameClone, postfix: new HarmonyMethod(typeof(Program), nameof(Noop)));
                Check(contract.IsActive(out _), "unrelated additional game callback leaves tracking contract valid");
                wrongOwner.UnpatchSelf();
                wrongOwner.Patch(gameClone, postfix: new HarmonyMethod(cloneCallback));
                Check(!contract.IsActive(out _), "duplicate clone callback under another owner is rejected");
                wrongOwner.UnpatchSelf();
                // Harmony's method-based duplicate removal can also remove the
                // same callback owned by Hunter. Restore a fresh test chain.
                owner.UnpatchSelf();
                foreach (Type patchClass in classes) owner.CreateClassProcessor(patchClass).Patch();
                foreach (MethodInfo callback in callbacks)
                {
                    wrongOwner.Patch(callback, prefix: new HarmonyMethod(typeof(Program), nameof(Noop)));
                    Check(!contract.IsActive(out _), "modified tracking callback is rejected: " + callback.DeclaringType!.Name);
                    wrongOwner.UnpatchSelf();
                    bool restored = contract.IsActive(out string reason);
                    Check(restored, "unmodified callback recognized after foreign patch removed: " + reason);
                }
            }
            finally { wrongOwner.UnpatchSelf(); owner.UnpatchSelf(); }
        }

        try
        {
            owner.Patch(gameClone, prefix: new HarmonyMethod(cloneCallback));
            owner.CreateClassProcessor(startPatch).Patch();
            owner.CreateClassProcessor(stopPatch).Patch();
            Check(!contract.IsActive(out _), "Clone callback in wrong patch kind is rejected");
        }
        finally { owner.UnpatchSelf(); }

        try
        {
            owner.CreateClassProcessor(clonePatch).Patch();
            owner.CreateClassProcessor(startPatch).Patch();
            owner.CreateClassProcessor(stopPatch).Patch();
            Check(contract.IsActive(out _), "original callbacks ready for scoped tracking execution");
            var mappings = (Dictionary<Attack, Attack>)contract.CloneSourcesField.GetValue(null)!;
            Attack source = (Attack)FormatterServices.GetUninitializedObject(typeof(Attack));
            Attack prepared = source.Clone();
            Check(mappings.TryGetValue(prepared, out Attack recorded) && ReferenceEquals(recorded, source),
                "actual patched Clone records result to source");
            // Adapter-level scoped deletion is covered by NativeSecondaryCompatibility.
            // This is the same foreign map entry, consumed here to isolate Hunter semantics.
            mappings.Remove(prepared);
            Attack runtime = prepared.Clone();
            Check(mappings.TryGetValue(runtime, out recorded) && ReferenceEquals(recorded, prepared),
                "runtime clone still records its prepared template");
            // Start's actual identity/consume IL is validated, but executing that
            // callback reaches GetPrefabName -> UnityEngine.Object initialization.
            // Do not substitute the native object model merely to claim it ran.
            Attack unrelated = source.Clone();
            Attack stopped = prepared.Clone();
            stopCallback.Invoke(null, new object[] { stopped });
            Check(!mappings.ContainsKey(stopped) && mappings.ContainsKey(unrelated), "actual Stop removes its entry and leaves unrelated clone");
            stopCallback.Invoke(null, new object[] { runtime });
            Check(!mappings.ContainsKey(runtime), "actual Stop consumes remaining runtime clone mapping");
            mappings.Remove(unrelated);
        }
        finally { owner.UnpatchSelf(); }
        Report(args[3]);
    }

    private static void Check(bool value, string description)
    {
        if (!value) throw new InvalidOperationException(description);
        _checks++;
    }

    private static void Report(string mode) => System.Console.WriteLine(
        $"PASS {mode}: {_checks} original-game Mono tracking-contract checks ({Contract.ValidatorType.Assembly.GetName().Name}). Original Start callback execution excluded (Unity native object initialization); its IL/registration is checked. No Unity scene, Hunter Awake, gameplay attacks or multiplayer executed.");

    // Optional final merged-DLL binding ensures the deployed helper, not only a
    // source-linked copy, passes the same original and adversarial checks.
    private sealed class Contract
    {
        internal static Type ValidatorType = typeof(HunterLegacyTrackingContract);
        private readonly object _value;
        private Contract(object value) { _value = value; }
        internal FieldInfo CloneSourcesField => (FieldInfo)ValidatorType.GetProperty("CloneSourcesField", All)!.GetValue(_value)!;
        internal static Contract Validate(Assembly hunter)
        {
            try { return new Contract(ValidatorType.GetMethod("Validate", All)!.Invoke(null, new object[] { hunter })!); }
            catch (TargetInvocationException e) when (e.InnerException is NotSupportedException) { throw e.InnerException; }
        }
        internal bool IsActive(out string reason)
        {
            object[] args = { "" };
            bool active = (bool)ValidatorType.GetMethod("IsActive", All)!.Invoke(_value, args)!;
            reason = (string)args[0];
            return active;
        }
    }
}
