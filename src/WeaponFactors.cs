using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

internal sealed class WeaponFactors : IDisposable
{
    private const string ProjectileKey = "hephtech-factor-shot";
    private readonly ICoreServerAPI api;
    private static WeaponFactors? active;
    private TagSetFast animals;
    private TagSetFast rust;
    private record Effect(float Standard, float Husk, float StandardBonus = 0, float HuskBonus = 0);
    private static readonly Dictionary<string, Effect> Effects = new(StringComparer.Ordinal)
    {
        ["rungin"] = new(2, 4),
        ["darkness"] = new(.15f, .30f),
        ["machine"] = new(.5f, 1),
        ["fungus"] = new(2, 3),
        ["vigilant"] = new(.10f, .15f, 3, 3.5f),
        ["divine"] = new(2, 3),
        ["heatsink"] = new(.5f, 1)
    };

    private sealed record Hit(EntityPlayer Player, string Kind, bool Husk);

    internal WeaponFactors(ICoreServerAPI api, Harmony harmony)
    {
        this.api = api;
        active = this;
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
        {
            animals = api.EntityTagRegistry.CreateTagSet((IEnumerable<string>)["animal"]);
            rust = api.EntityTagRegistry.CreateTagSet((IEnumerable<string>)["rust-creature"]);
        });
        api.Event.OnEntitySpawn += CaptureProjectile;
        api.Event.OnEntityDeath += DropFactor;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.ReceiveDamage)),
            prefix: new HarmonyMethod(typeof(WeaponFactors), nameof(BeforeDamage)),
            postfix: new HarmonyMethod(typeof(WeaponFactors), nameof(AfterDamage)));
    }

    internal static string? Kind(ItemStack? stack)
    {
        string? id = stack?.Collectible?.Attributes?["hephtechFactor"].AsString();
        // Other mods may add Factors and handle the effect themselves, so any named Factor fits the socket.
        return string.IsNullOrEmpty(id) ? null : id;
    }

    internal static bool IsHuskblade(ItemStack stack) =>
        stack.Collectible.Code is { Domain: "hephtech", Path: "blade-huskblade-steel" } ||
        stack.Collectible.Attributes?["hephtechHuskblade"].AsBool() == true;

    internal static string Tooltip(ItemStack weapon, ItemStack factor)
    {
        var id = Kind(factor);
        if (id == null) return "";
        string text = factor.Collectible.Attributes?["hephtechFactorText"].AsString() ?? $"hephtech:factor-{id}";
        return Lang.Get($"{text}-{(IsHuskblade(weapon) ? "husk" : "normal")}");
    }

    private static ItemStack? HeldWeapon(EntityPlayer player) => player.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;

    private static float Wear(ItemStack weapon)
    {
        int max = weapon.Collectible.GetMaxDurability(weapon);
        return max <= 0 ? 0 : 1 - Math.Clamp(weapon.Collectible.GetRemainingDurability(weapon) / (float)max, 0, 1);
    }

    private static string? SocketedKind(ItemStack weapon, IWorldAccessor world) =>
        Kind(SwordFittings.Installed(weapon, "factor", world));

    private static void CaptureProjectile(Entity entity)
    {
        if (entity is not IProjectile { FiredBy: EntityPlayer player } shot ||
            shot.ProjectileStack?.Collectible == null) return;
        var weapon = shot.ProjectileStack;
        var factor = SocketedKind(weapon, entity.World);
        if (factor == null && HeldWeapon(player) is { } held &&
            held.Collectible.GetTags(held).Overlaps(SwordFittings.RangedWeaponTag))
        {
            weapon = held;
            factor = SocketedKind(held, entity.World);
        }
        if (factor == null) return;
        entity.WatchedAttributes.SetString(ProjectileKey, factor);
        entity.WatchedAttributes.SetBool(ProjectileKey + "-husk", IsHuskblade(weapon));
        entity.WatchedAttributes.SetFloat(ProjectileKey + "-wear", Wear(weapon));
    }

    private static void BeforeDamage(Entity __instance, DamageSource __0, ref float __1, out Hit? __state)
    {
        __state = null;
        if (active is not { } mod || __instance.World.Side != EnumAppSide.Server || __1 <= 0 ||
            __0?.Type is not (EnumDamageType.BluntAttack or EnumDamageType.SlashingAttack or EnumDamageType.PiercingAttack or EnumDamageType.Tearing) ||
            __0.GetCauseEntity() is not EntityPlayer player || player == __instance) return;

        string? kind;
        bool husk;
        float wear;
        if (__0.SourceEntity is IProjectile && __0.SourceEntity.WatchedAttributes.HasAttribute(ProjectileKey))
        {
            var shot = __0.SourceEntity.WatchedAttributes;
            kind = shot.GetString(ProjectileKey);
            husk = shot.GetBool(ProjectileKey + "-husk");
            wear = shot.GetFloat(ProjectileKey + "-wear");
        }
        else
        {
            var weapon = __0.SourceEntity is IProjectile projectile ? projectile.ProjectileStack :
                __0.SourceEntity == player || __0.Source == EnumDamageSource.Player ? HeldWeapon(player) : null;
            if (weapon == null) return;
            kind = SocketedKind(weapon, mod.api.World);
            husk = IsHuskblade(weapon);
            wear = Wear(weapon);
        }

        if (kind == null || !Effects.TryGetValue(kind, out var effect)) return;
        float strength = husk ? effect.Husk : effect.Standard;
        switch (kind)
        {
            case "rungin":
                __1 += (float)mod.api.World.Rand.NextDouble() * strength;
                break;
            case "machine":
                __1 *= 1 + wear * strength;
                break;
            case "fungus" when __instance.Properties.Tags.Overlaps(mod.animals) || IsFungus(__instance.Code):
            case "divine" when __instance.Properties.Tags.Overlaps(mod.rust) || IsFungus(__instance.Code):
                __1 *= strength;
                break;
            case "vigilant" when mod.api.World.Rand.NextDouble() < strength:
                __1 *= husk ? effect.HuskBonus : effect.StandardBonus;
                break;
            case "darkness":
            case "heatsink":
                __state = new Hit(player, kind, husk);
                break;
        }
    }

    private static void AfterDamage(Entity __instance, bool __result, Hit? __state)
    {
        if (!__result || __state is not { } hit || active is not { } mod) return;
        var effect = Effects[hit.Kind];
        float strength = hit.Husk ? effect.Husk : effect.Standard;
        if (hit.Kind == "heatsink")
        {
            if (hit.Player.LeftHandItemSlot?.Itemstack is { } offhand &&
                offhand.Collectible.GetLightHsv(mod.api.World.BlockAccessor, null, offhand) is { Length: >= 3 } light && light[2] > 0 &&
                hit.Player.GetBehavior<EntityBehaviorHealth>() is { } health && hit.Player.Alive)
                health.Health = Math.Min(health.MaxHealth, health.Health + strength);
        }
        else if (__instance.Alive && mod.api.World.Rand.NextDouble() < strength &&
                 __instance.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager is { } tasks)
        {
            var target = mod.api.World.GetNearestEntity(__instance.Pos.XYZ, 8, 6, entity =>
                entity.Alive && entity is EntityAgent && entity != __instance && entity != hit.Player &&
                entity.Pos.Dimension == __instance.Pos.Dimension);
            tasks.StopTasks();
            if (target != null) tasks.Notify("seekEntity", target);
        }
    }

    private static bool IsFungus(AssetLocation? code) => code is { Domain: "retrotale" } &&
        (code.Path.StartsWith("reishin", StringComparison.Ordinal) || code.Path.StartsWith("jellyreishin", StringComparison.Ordinal) ||
        code.Path.StartsWith("tiollic", StringComparison.Ordinal) || code.Path.StartsWith("glirt", StringComparison.Ordinal) ||
        code.Path is "sod" or "royal-razorback-male" or "shroomlord");

    private void DropFactor(Entity entity, DamageSource damage)
    {
        if (damage?.GetCauseEntity() is not EntityPlayer || entity.Code is not { } code) return;
        var (id, odds) = DropRule(code);
        if (id != null && api.World.Rand.Next(odds) == 0 &&
            api.World.GetItem(new AssetLocation("hephtech", $"factor-{id}")) is { } factor)
            api.World.SpawnItemEntity(new ItemStack(factor), entity.Pos.XYZ);
    }

    internal static (string? Id, int Odds) DropRule(AssetLocation code) => code switch
        {
            { Domain: "game", Path: "eidolon-immobilized" or "eidolon-locomotion" } => ("rungin", 8),
            { Domain: "game", Path: "bear-brown-adult-male" or "bear-brown-adult-female" or "bear-brown-male" or "bear-brown-female" } => ("rungin", 50),
            { Domain: "game", Path: "bowtorn-nightmare" or "shiver-bellhead" or "shiver-bellhead-nightmare" } => ("darkness", 12),
            { Domain: "game", Path: "bell-normal" or "locust-corrupt" or "locust-bronze" } => ("machine", 12),
            { Domain: "retrotale", Path: "jellyreishin" or "jelly-reishin" or "reishin-jelly" } => ("fungus", 1),
            { Domain: "standresolute", Path: "valkoyev" } or { Domain: "retrotale", Path: "resolute-valkoyev" } => ("vigilant", 1),
            { Domain: "retrotale" or "standresolute", Path: "archvalkoyev" } or
            { Domain: "rustremover", Path: "archvalkoyev-creation" } => ("divine", 1),
            { Domain: "retrotale", Path: "embergloss" } => ("heatsink", 1),
            _ => (null, 1)
        };

    public void Dispose()
    {
        if (active == this) active = null;
        api.Event.OnEntitySpawn -= CaptureProjectile;
        api.Event.OnEntityDeath -= DropFactor;
    }
}
