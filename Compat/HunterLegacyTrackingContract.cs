using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SecondaryAttacks;

// This is a deliberately narrow contract for Hunter's private clone bookkeeping,
// not a claim that arbitrary future Hunter code is semantically equivalent.
// Version, MVID, metadata tokens, branch byte offsets and unrelated ammo rules/logs
// are not compatibility gates. Structural work runs once per adapter lifetime.
internal sealed class HunterLegacyTrackingContract
{
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
    private const string Owner = "Dreanegade.Hunter_Legacy";
    internal FieldInfo CloneSourcesField { get; }
    private readonly MethodInfo[] _targets;
    private readonly MethodInfo[] _callbacks;

    private HunterLegacyTrackingContract(FieldInfo field, MethodInfo[] targets, MethodInfo[] callbacks)
    {
        CloneSourcesField = field;
        _targets = targets;
        _callbacks = callbacks;
    }

    internal static HunterLegacyTrackingContract Validate(Assembly assembly)
    {
        Type tracking = assembly.GetType("Hunter_Legacy.AmmoUsageOverride", true)!;
        FieldInfo clones = Field(tracking, "CloneSources", typeof(Dictionary<Attack, Attack>));
        Require(clones.IsPrivate && clones.IsStatic && clones.IsInitOnly, "CloneSources must remain private static readonly.");
        FieldInfo starting = Field(tracking, "s_startingAttack", typeof(Attack));
        Type state = tracking.GetNestedType("AttackState", BindingFlags.NonPublic)
                     ?? throw Unsupported("AttackState is missing.");
        FieldInfo states = Field(tracking, "AttackStates", typeof(Dictionary<,>).MakeGenericType(typeof(Attack), state));
        Require(starting.IsStatic && states.IsStatic, "Hunter tracking fields must remain static.");
        MethodInfo clone = Callback(tracking, "Attack_Clone_Patch", "Postfix", new[] { typeof(Attack), typeof(Attack) }, new[] { "__instance", "__result" });
        MethodInfo start = Callback(tracking, "Attack_Start_Patch", "Prefix", new[] { typeof(Attack), typeof(Humanoid), typeof(ItemDrop.ItemData) }, new[] { "__instance", "character", "weapon" });
        MethodInfo stop = Callback(tracking, "Attack_Stop_Patch", "Postfix", new[] { typeof(Attack) }, new[] { "__instance" });
        var members = new Dictionary<MemberInfo, string>
        {
            [clones] = "CloneSources", [starting] = "s_startingAttack", [states] = "AttackStates",
            [Field(typeof(ItemDrop.ItemData), "m_shared", typeof(ItemDrop.ItemData.SharedData))] = "m_shared",
            [Field(typeof(ItemDrop.ItemData.SharedData), "m_attack", typeof(Attack))] = "m_attack",
            [Field(typeof(ItemDrop.ItemData.SharedData), "m_secondaryAttack", typeof(Attack))] = "m_secondaryAttack",
            [Method(typeof(Dictionary<Attack, Attack>), "set_Item", typeof(void), typeof(Attack), typeof(Attack))] = "set_Item",
            [Method(typeof(Dictionary<Attack, Attack>), "TryGetValue", typeof(bool), typeof(Attack), typeof(Attack).MakeByRefType())] = "TryGetValue",
            [Method(typeof(Dictionary<Attack, Attack>), "Remove", typeof(bool), typeof(Attack))] = "Remove",
            [Method(states.FieldType, "Remove", typeof(bool), typeof(Attack))] = "RemoveState",
            [Method(tracking, "GetPrefabName", typeof(string), typeof(ItemDrop.ItemData))] = "GetPrefabName"
        };
        List<CodeInstruction> cloneCode = Instructions(clone), startCode = Instructions(start), stopCode = Instructions(stop);
        Require(Normalize(cloneCode, cloneCode.Count, members) == CloneShape, "Clone no longer records precisely result -> source.");
        Require(startCode.Count > 64 && Normalize(startCode, 64, members) == StartShape,
            "Start no longer resolves primary/secondary template identity and consumes the runtime clone mapping.");
        Require(Normalize(stopCode, stopCode.Count, members) == StopShape, "Stop no longer removes only this attack's tracking entries.");
        // The reviewed prefix/suffix can change ammo rules or logging independently.
        // Additional direct users of the private dictionary require a new review.
        foreach (Type type in NestedTypes(tracking))
        foreach (MethodBase method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
        {
            if (method.GetMethodBody() == null) continue;
            List<CodeInstruction> code = Instructions(method, rejectExceptionRegions: false);
            var uses = code.Select((instruction, index) => (instruction, index))
                .Where(x => Equals(x.instruction.operand, clones)).ToArray();
            if (uses.Length == 0) continue;
            if (method == clone || method == start || method == stop)
            {
                Require(uses.Length == (method == start ? 2 : 1) && uses.All(x => x.instruction.opcode == OpCodes.Ldsfld),
                    "Additional clone tracking operations were found.");
            }
            else
            {
                Require(method is ConstructorInfo && method.Name == ".cctor" && method.IsStatic && method.DeclaringType == tracking && method.GetMethodBody()!.ExceptionHandlingClauses.Count == 0 && uses.Length == 1 &&
                    uses[0].instruction.opcode == OpCodes.Stsfld && uses[0].index > 0 &&
                    code[uses[0].index - 1].opcode == OpCodes.Newobj &&
                    code[uses[0].index - 1].operand is ConstructorInfo constructor && constructor.DeclaringType == clones.FieldType &&
                    constructor.GetParameters().Length == 0, "Unreviewed user or initialization of CloneSources.");
            }
        }
        MethodInfo[] targets = { Method(typeof(Attack), "Clone", typeof(Attack)), UniqueTarget("Start"), Method(typeof(Attack), "Stop", typeof(void)) };
        return new HunterLegacyTrackingContract(clones, targets, new[] { clone, start, stop });
    }

    // Called at the preparation/mutation boundary, not each gameplay frame.
    // Harmony may add/remove hooks after Awake; do not cache registration success.
    internal bool IsActive(out string reason)
    {
        for (int i = 0; i < _callbacks.Length; i++)
        {
            MethodInfo callback = _callbacks[i];
            Patches? hooks = Harmony.GetPatchInfo(_targets[i]);
            IEnumerable<Patch>? expected = i == 1 ? hooks?.Prefixes : hooks?.Postfixes;
            int matches = expected?.Count(p => p.PatchMethod == callback && p.owner == Owner) ?? 0;
            if (matches != 1 || hooks == null || AllPatches(hooks).Count(p => p.PatchMethod == callback) != 1)
            {
                reason = $"Hunter's {callback.DeclaringType?.Name}.{callback.Name} hook is missing, duplicated or registered with an unexpected owner/kind.";
                return false;
            }
            Patches? callbackHooks = Harmony.GetPatchInfo(callback);
            if (callbackHooks != null && AllPatches(callbackHooks).Any())
            {
                reason = $"Hunter's {callback.DeclaringType?.Name}.{callback.Name} callback is itself patched.";
                return false;
            }
        }
        reason = string.Empty;
        return true;
    }

    private static IEnumerable<Patch> AllPatches(Patches patches) => patches.Prefixes.Concat(patches.Postfixes).Concat(patches.Transpilers).Concat(patches.Finalizers);
    private static IEnumerable<Type> NestedTypes(Type type)
    {
        yield return type;
        foreach (Type child in type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
        foreach (Type descendant in NestedTypes(child)) yield return descendant;
    }
    private static FieldInfo Field(Type type, string name, Type fieldType)
    {
        FieldInfo? field = type.GetField(name, Declared);
        Require(field != null && field.FieldType == fieldType, $"{type.FullName}.{name} changed type or is missing.");
        return field!;
    }
    private static MethodInfo Method(Type type, string name, Type returns, params Type[] parameters)
    {
        MethodInfo? method = type.GetMethod(name, Declared, null, parameters, null);
        Require(method != null && method.ReturnType == returns && !method.ContainsGenericParameters,
            $"{type.FullName}.{name} changed signature or is missing.");
        return method!;
    }
    private static MethodInfo Callback(Type owner, string nested, string name, Type[] parameters, string[] names)
    {
        Type type = owner.GetNestedType(nested, BindingFlags.NonPublic) ?? throw Unsupported($"{nested} is missing.");
        MethodInfo method = Method(type, name, typeof(void), parameters);
        Require(method.IsStatic && method.IsPrivate && method.GetParameters().Select(p => p.Name).SequenceEqual(names), $"{nested}.{name} binding changed.");
        return method;
    }
    private static MethodInfo UniqueTarget(string name)
    {
        MethodInfo[] methods = typeof(Attack).GetMethods(Declared).Where(m => m.Name == name && !m.IsStatic).ToArray();
        Require(methods.Length == 1 && methods[0].ReturnType == typeof(bool), $"Attack.{name} is ambiguous or changed.");
        return methods[0];
    }
    private static List<CodeInstruction> Instructions(MethodBase method, bool rejectExceptionRegions = true)
    {
        MethodBody? body = method.GetMethodBody();
        Require(body != null && (!rejectExceptionRegions || body.ExceptionHandlingClauses.Count == 0), $"Unsupported exception region/body in {method.Name}.");
        var result = new List<CodeInstruction>();
        var pending = new List<Label>();
        foreach (CodeInstruction original in PatchProcessor.GetOriginalInstructions(method))
        {
            // Copy labels so normalization never mutates Harmony's input stream.
            var instruction = new CodeInstruction(original);
            pending.AddRange(instruction.labels);
            if (instruction.opcode == OpCodes.Nop) continue;
            instruction.labels = new List<Label>(pending);
            pending.Clear();
            result.Add(instruction);
        }
        Require(pending.Count == 0, "Branch to trailing no-op is unsupported.");
        return result;
    }
    private static string Normalize(List<CodeInstruction> code, int count, Dictionary<MemberInfo, string> members)
    {
        var locals = new Dictionary<int, int>();
        var labels = new Dictionary<Label, int>();
        for (int i = 0; i < code.Count; i++) foreach (Label label in code[i].labels) labels[label] = i;
        var result = new List<string>();
        for (int i = 0; i < count; i++)
        {
            CodeInstruction instruction = code[i];
            string name = instruction.opcode.Name!;
            if (name.EndsWith(".s", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 2);
            object? operand = instruction.operand;
            foreach (string operation in new[] { "ldarg", "ldloc", "stloc", "ldloca" })
            {
                if (name.StartsWith(operation + ".", StringComparison.Ordinal))
                {
                    operand = int.Parse(name.Substring(operation.Length + 1));
                    name = operation;
                    break;
                }
            }
            if (name == "ldarg" || name == "ldloc" || name == "stloc" || name == "ldloca")
            {
                int index = operand is LocalVariableInfo variable ? variable.LocalIndex :
                    operand is ParameterInfo parameter ? parameter.Position : Convert.ToInt32(operand);
                if (name != "ldarg")
                {
                    if (!locals.TryGetValue(index, out int local)) locals[index] = local = locals.Count;
                    index = local;
                }
                result.Add(name + " " + index);
            }
            else if (name == "ldc.i4" && (Convert.ToInt32(operand) == 0 || Convert.ToInt32(operand) == 1))
            {
                result.Add("ldc.i4." + Convert.ToInt32(operand));
            }
            else if (operand is Label branch)
            {
                Require(labels.TryGetValue(branch, out int target), "Unresolved branch target.");
                result.Add(name + " " + target);
            }
            else if (operand is MemberInfo member)
            {
                Require(members.TryGetValue(member, out string? identity), "Unexpected member in tracking contract.");
                result.Add(name + " " + identity);
            }
            else
            {
                Require(operand == null, "Unexpected operand in tracking contract.");
                result.Add(name);
            }
        }
        return string.Join(";", result);
    }
    private static void Require(bool condition, string reason) { if (!condition) throw Unsupported(reason); }
    private static NotSupportedException Unsupported(string reason) => new("Hunter clone tracking contract: " + reason);

    private const string CloneShape = "ldarg 0;brfalse 4;ldarg 1;brtrue 5;ret;ldsfld CloneSources;ldarg 1;ldarg 0;callvirt set_Item;ret";
    private const string StartShape = "ldarg 0;stsfld s_startingAttack;ldarg 2;call GetPrefabName;stloc 0;ldc.i4.0;stloc 1;ldc.i4.0;stloc 2;ldarg 0;brfalse 64;ldarg 2;brfalse 64;ldarg 2;ldfld m_shared;brfalse 64;ldarg 0;ldarg 2;ldfld m_shared;ldfld m_secondaryAttack;bne.un 26;ldc.i4.1;stloc 1;ldc.i4.1;stloc 2;br 64;ldarg 0;ldarg 2;ldfld m_shared;ldfld m_attack;bne.un 36;ldc.i4.0;stloc 1;ldc.i4.1;stloc 2;br 64;ldsfld CloneSources;ldarg 0;ldloca 3;callvirt TryGetValue;brfalse 64;ldloc 3;ldarg 2;ldfld m_shared;ldfld m_secondaryAttack;bne.un 51;ldc.i4.1;stloc 1;ldc.i4.1;stloc 2;br 60;ldloc 3;ldarg 2;ldfld m_shared;ldfld m_attack;bne.un 60;ldc.i4.0;stloc 1;ldc.i4.1;stloc 2;ldsfld CloneSources;ldarg 0;callvirt Remove;pop";
    private const string StopShape = "ldarg 0;brtrue 3;ret;ldsfld AttackStates;ldarg 0;callvirt RemoveState;pop;ldsfld CloneSources;ldarg 0;callvirt Remove;pop;ret";
}
