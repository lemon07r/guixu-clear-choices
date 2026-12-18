using System;
using System.Collections.Generic;
using System.Linq;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using Xgame.Application.Cognition;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class CombatPreviewer
{
    private static readonly int DefaultSummonCap = new CombatSetup
    {
        Arena = default,
        Units = Array.Empty<UnitStart>(),
        Skills = new Dictionary<string, SkillSpec>(),
        Policies = new Dictionary<string, PolicyWeights>(),
        DefeatThresholdPct = 0
    }.SummonCapPerTeam;

    internal static string BeastEvasionText(CombatModelDefinition combat) => PreviewText.L(
        $"妖兽作为守方额外获得 {combat.BeastEvasionPct:+0.##;-0.##;0}% 闪避，每高于对手一大境再增加 {combat.BeastEvasionPerRealmPct:0.##} 个百分点",
        $"Defending beasts get {combat.BeastEvasionPct:+0.##;-0.##;0}% evasion, plus {combat.BeastEvasionPerRealmPct:0.##} percentage points per realm above the attacker");

    private static bool IsWildOverride(CultivationModelDefinition model, string realm, bool isWild,
        double vitScale, double dmgScale, double guard, double resist) =>
        isWild && (Math.Abs(vitScale - 1.0) > 0.001
            || Math.Abs(dmgScale - model.BeastDamageOf(realm)) > 0.001
            || Math.Abs(guard - model.BeastGuardOf(realm)) > 0.001
            || Math.Abs(resist - model.BeastStatusResistOf(realm)) > 0.001);

    public static string BuildFaceoffBreakdown(
        IContentCatalog content,
        WorldSnapshot? world,
        BattleView view,
        int allyTeam)
    {
        var lb = new PreviewText.LedgerBuilder(18);
        lb.Group(PreviewText.L("战前机制透视", "Pre-Battle Mechanics"));
        CombatModelDefinition combat = content.CombatModel;

        var setup = view.Session?.Setup;
        if (setup != null)
        {
            string stakeText = setup.Stake switch
            {
                Stake.Spar => PreviewText.L($"切磋（败北线 {setup.DefeatThresholdPct}% 气血）", $"Spar (defeat threshold: {setup.DefeatThresholdPct}% HP)"),
                Stake.Contest => PreviewText.L($"较艺/争锋（败北线 {setup.DefeatThresholdPct}% 气血）", $"Contest (defeat threshold: {setup.DefeatThresholdPct}% HP)"),
                _ => PreviewText.L("死斗（气血归零即分生死）", "Duel (lethal at 0 HP)")
            };
            lb.Row(setup.Stake == Stake.Duel ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Plain,
                PreviewText.L("交锋性质", "Stakes"), stakeText);

            if (setup.Flee != null)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("撤离规则", "Flee Rule"),
                    PreviewText.L($"开战 {setup.Flee.OpensAfter:0.#}s 后开放出口，站定读条 {setup.Flee.HoldSeconds:0.#}s 脱战",
                        $"Exits open after {setup.Flee.OpensAfter:0.#}s; hold {setup.Flee.HoldSeconds:0.#}s to flee"));
            }
            if (setup.StalemateSeconds > 0)
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("僵持裁定", "Stalemate"),
                    PreviewText.L($"滚动比较 {setup.StalemateSeconds:0.#} 秒前后的各队气血与护盾总和；若各队总和均未减少，则裁定一方获胜或判平。",
                        $"Compares each team's combined HP and shields across a rolling {setup.StalemateSeconds:0.#}s window. If no team ends the window lower, the fight ends in a judged win or a draw."));
            }
        }

        var foes = view.Actors.Where(a => a.Team != allyTeam).ToList();
        bool hasKnownBeast = false;
        var beastScales = new List<(string Realm, bool IsWild, double VitScale, double DmgScale, double Guard, double Resist)>();
        var model = content.CultivationModel;
        foreach (var foe in foes)
        {
            if (!foe.IsBeast) continue;
            hasKnownBeast = true;
            // Awakened characters retain beast evasion, but CombatService builds their stats as people.
            if (foe.Person is { IsAwakenedBeast: true }) continue;
            BeastSpecies? sp = !string.IsNullOrEmpty(foe.BeastSpeciesId)
                ? content.BeastCatalog.Species.FirstOrDefault(s => s.Id == foe.BeastSpeciesId)
                : null;
            string? realm = !string.IsNullOrEmpty(foe.CombatRealm) ? foe.CombatRealm : sp?.Realm;
            if (!string.IsNullOrEmpty(realm))
            {
                // BeastCombatRules.ToCombatant(BeastCompanion, ...) is the only wild: false path and stamps
                // PersonId = BeastId, so any roster beast (player- or NPC-owned) fights as contracted.
                bool isWild = world == null || !world.BeastRoster.Any(b => string.Equals(b.BeastId, foe.PersonId, StringComparison.Ordinal));
                double vitScale = isWild ? model.WildBeastVitalityOf(realm) : 1.0;
                double dmgScale = isWild ? model.WildBeastDamageOf(realm) : model.BeastDamageOf(realm);
                double guard = isWild ? model.WildBeastGuardOf(realm) : model.BeastGuardOf(realm);
                double resist = isWild ? model.WildBeastStatusResistOf(realm) : model.BeastStatusResistOf(realm);
                if ((Math.Abs(dmgScale - 1.0) > 0.001 || IsWildOverride(model, realm, isWild, vitScale, dmgScale, guard, resist))
                    && !beastScales.Any(x => x.Realm == realm && x.IsWild == isWild))
                {
                    beastScales.Add((realm, isWild, vitScale, dmgScale, guard, resist));
                }
            }
        }

        if (view.Boss)
        {
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("头目/独行加成", "Boss/Solo Scaling"),
                PreviewText.L("头目与独行强敌可有气血及伤害倍率，具体取决于敌人类型与交锋条件",
                    "Bosses and solo foes can have HP and damage scaling, depending on foe type and encounter."));
        }

        if (hasKnownBeast)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("妖兽隐藏机制", "Beast Hidden Rule"),
                BeastEvasionText(combat));
            if (beastScales.Count > 0)
            {
                bool anyBuff = beastScales.Any(x => x.DmgScale > 1.0 || x.VitScale > 1.0);
                string desc = string.Join("；", beastScales.Select(x =>
                {
                    string rName = PreviewText.T(x.Realm);
                    if (!IsWildOverride(model, x.Realm, x.IsWild, x.VitScale, x.DmgScale, x.Guard, x.Resist))
                    {
                        return PreviewText.L($"{rName} 杀伐/道法 ×{x.DmgScale:0.##}", $"{rName} Might & Dao ×{x.DmgScale:0.##}");
                    }
                    // Wild-only overrides (cultivation_model wildBeast*ByRealm) do not apply to contracted pets.
                    var parts = new List<string>();
                    if (Math.Abs(x.VitScale - 1.0) > 0.001) parts.Add(PreviewText.L($"气血额外 ×{x.VitScale:0.##}", $"HP extra ×{x.VitScale:0.##}"));
                    if (Math.Abs(x.DmgScale - 1.0) > 0.001) parts.Add(PreviewText.L($"杀伐/道法 ×{x.DmgScale:0.##}", $"Might & Dao ×{x.DmgScale:0.##}"));
                    if (x.Guard > 0) parts.Add(PreviewText.L($"御伐/御法 {x.Guard:0.#}", $"Phys/Spell Def {x.Guard:0.#}"));
                    if (x.Resist > 0) parts.Add(PreviewText.L($"状态抗性 {x.Resist:0.#}", $"Status Resist {x.Resist:0.#}"));
                    return PreviewText.L($"野生{rName}：{string.Join("、", parts)}（契约灵宠不受此加成）",
                        $"Wild {rName}: {string.Join(", ", parts)} (contracted pets exempt)");
                }));
                lb.Row(anyBuff ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                    PreviewText.L("高境/野生妖兽倍率", "High-Realm / Wild Beast Scaling"), desc);
            }
            if (combat.LowQiSoloMaxStage > 0)
            {
                string unbuffed = combat.LowQiSoloBeastVitalityScale == 1 && combat.LowQiSoloBeastDamageScale == 1
                    ? PreviewText.L("（无加成）", " (no buff)") : "";
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("炼气初期遭遇战", "Early-Qi Encounters"),
                    PreviewText.L($"玩家亲自操控炼气 1–{combat.LowQiSoloMaxStage} 层的角色迎战时，遭遇战中独行、非头目的妖兽气血 ×{combat.LowQiSoloBeastVitalityScale:0.##}，伤害 ×{combat.LowQiSoloBeastDamageScale:0.##}",
                        $"When the player controls a fighter at Qi stages 1–{combat.LowQiSoloMaxStage}, a solo non-boss encounter beast has HP ×{combat.LowQiSoloBeastVitalityScale:0.##} and damage ×{combat.LowQiSoloBeastDamageScale:0.##}") + unbuffed);
            }
        }

        if (combat.AllStances.TryGetValue("decisive", out CombatStanceDefinition? stance))
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("战姿 · 速决", "Stance · Decisive"),
                PreviewText.L($"造成伤害 {PreviewText.Signed(stance.DamageBonusPct)}%，受到伤害 {PreviewText.Signed(stance.IncomingDamageBonusPct)}%",
                    $"{PreviewText.Signed(stance.DamageBonusPct)}% damage dealt, {PreviewText.Signed(stance.IncomingDamageBonusPct)}% damage taken"));
        }

        if (view.CaptureOffered)
        {
            double hold = content.BeastTamingModel.Battle.HoldSeconds;
            string captureDetail = PreviewText.L($"压至残血后读条 {hold:0.#}s 结印收服（1 HP 时成功率最高）",
                $"Channel {hold:0.#}s when low HP to capture (best odds at 1 HP)");
            var capUnit = view.Session?.Units.FirstOrDefault(u => u.Team != allyTeam && u.Start.Capture?.ChanceAt != null);
            if (capUnit?.Start.Capture?.ChanceAt is { } chanceAt)
            {
                int cap = Math.Max(1, capUnit.Start.VitalityCap);
                int curHp = capUnit.Start.StartingVitality > 0 ? capUnit.Start.StartingVitality : cap;
                int curPct = (int)Math.Round(chanceAt(curHp, cap) * 100.0);
                int lowPct = (int)Math.Round(chanceAt(1, cap) * 100.0);
                string contract = world != null
                    ? (world.PlayerCharacter.Profile.CraftAptitudes.GetValueOrDefault("御兽") >= content.BeastTamingModel.CompanionAptitude
                        ? PreviewText.L("本命灵兽", "Companion")
                        : PreviewText.L("灵契暂从", "Bargain"))
                    : string.Empty;
                string contractPart = string.IsNullOrEmpty(contract) ? "" : $" · {contract}";
                captureDetail = PreviewText.L($"当前 {curPct}% → 1 HP {lowPct}% · 读条 {hold:0.#}s{contractPart}",
                    $"Now {curPct}% -> 1 HP {lowPct}% · {hold:0.#}s hold{contractPart}");
            }
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("御兽收服", "Beast Capture"), captureDetail);
        }

        if (world != null && setup?.Stake == Stake.Duel && world.Party?.BeastIds is { Count: > 0 } partyBeasts)
        {
            bool hasAlivePartyBeast = world.PlayerBeasts.Any(b => b.IsAlive && partyBeasts.Contains(b.BeastId));
            if (hasAlivePartyBeast)
            {
                bool spared = PetSparing.Knows(world.PlayerCharacter, content);
                lb.Row(spared ? TooltipLedger.Tone.Plain : TooltipLedger.Tone.Loss,
                    PreviewText.L("灵兽战损", "Pet Stakes"),
                    spared
                        ? PreviewText.L("已习得护宠功法：灵兽重创将保命送回灵兽园", "Pet-Sparing active: fatal blow saves pet to Garden")
                        : PreviewText.L("生死战中灵兽被重创过量可能永久战殁", "Lethal fight: severe overkill can permanently slay your pet"));
            }
        }

        if (view.Session?.PuppetUnits.Count > 0 || setup?.Summons?.Count > 0)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("战傀折算", "Puppet Scaling"),
                PreviewText.L($"战傀入战杀伐/道法 ×{combat.PuppetDamageScale:0.##}，气血 ×{combat.PuppetVitalityScale:0.##}，击退 ×{combat.PuppetPushScale:0.##}",
                    $"Combat puppets scale Attack/Dao ×{combat.PuppetDamageScale:0.##}, HP ×{combat.PuppetVitalityScale:0.##}, Knockback ×{combat.PuppetPushScale:0.##}"));
        }

        if (world != null)
        {
            string? veiledNote = CheckVeiledNote(world, content, foes);
            if (!string.IsNullOrEmpty(veiledNote))
            {
                lb.Tail(veiledNote);
            }
        }

        return lb.Build();
    }

    private static string CheckVeiledNote(WorldSnapshot world, IContentCatalog content, List<BattleActorView> foes)
    {
        foreach (var foe in foes)
        {
            if (!foe.IsBeast && foe.Person != null && foe.PersonId != world.PlayerPersonId)
            {
                if (!CognitionService.SeenCultivation(world, content, world.PlayerPersonId, foe.Person).HasValue)
                {
                    return PreviewText.L("对方修为尚在迷雾之中，未探明前不泄底细。", "Opponent cultivation is veiled by Spirit Sense fog.");
                }
            }
        }
        return string.Empty;
    }

    public static string BuildMethodExtraTooltip(
        IContentCatalog content,
        WorldCharacter? player,
        CombatMethodDefinition? method,
        int rank = 1)
    {
        if (method == null)
        {
            return string.Empty;
        }

        method = method.AtRank(Math.Max(1, rank));
        var lines = new List<string>();

        // Scaling & fixed/sealed damage rule
        if (method.Damage > 0)
        {
            bool isSpell = !string.IsNullOrEmpty(method.AttackStat) &&
                method.AttackStat.StartsWith("spell", StringComparison.OrdinalIgnoreCase);
            string stat = isSpell
                ? PreviewText.L("道法", "Dao")
                : PreviewText.L("杀伐", "Might");
            lines.Add(PreviewText.L(
                $"· 伤害属性：{stat}（注：定值/固伤不暴击亦不触发吸血）",
                $"· Scaling: {stat} (note: flat/sealed damage cannot crit or lifesteal)"));
        }

        double baseMana = method.FocusCost;
        double entryDiscount = 0;
        if (player != null && baseMana > 0)
        {
            // The panel is outside combat. Use the loadout's entry statuses, not temporary in-fight buffs.
            var loadout = CombatService.LoadoutFor(player, content.CombatMethods, new CombatStanceDefinition(),
                content.CultivationModel, content.Items, content.Effects, content.CombatModel,
                content.CultivationMethods, content.Engravings);
            if (loadout.Methods.FirstOrDefault(m => m.Id == method.Id) is CombatMethodDefinition equipped)
            {
                baseMana = equipped.FocusCost;
            }
            else if (method.Id.StartsWith("method.spell.", StringComparison.Ordinal))
            {
                double adjustment = ActiveEffectRules.WorldBonusPct(player, content.Items, content.Effects,
                    content.Engravings, content.CultivationMethods, "spell_focus_cost", content.CombatMethods);
                if (adjustment != 0)
                {
                    baseMana = Math.Max(1, Math.Floor(baseMana * (1 + adjustment / 100)));
                }
            }
            entryDiscount = loadout.EntryStatusList.Where(e => e.Kind == EffectKind.FocusDiscount && !e.IsInstant)
                .GroupBy(e => e.Id, StringComparer.Ordinal)
                .Sum(g => g.Aggregate((a, b) => b.Might.Exceeds(a.Might) ? b : a).AmountPct);
        }

        if (method.FocusCost > 0)
        {
            int rounded = (int)Math.Round(baseMana);
            double discount = Math.Clamp(entryDiscount, 0.0, 90.0);
            int cost = rounded > 0 && discount > 0
                ? Math.Max(1, (int)Math.Floor(rounded * (100 - discount) / 100))
                : rounded;
            lines.Add(discount > 0 ? PreviewText.L(
                $"· 常规施法灵力消耗：{rounded} → {cost}（已知入场效果减免 {discount:0.##}%）",
                $"· Normal cast cost: {rounded} mana → {cost} with {discount:0.##}% from known entry effects") : PreviewText.L(
                $"· 常规施法灵力消耗：{rounded}（未计战中减耗）", $"· Normal cast cost: {rounded} mana before in-fight discounts"));
            lines.Add(PreviewText.L("· 战中减耗合计封顶 90%，正消耗减免后向下取整，最低 1 点；触发免耗时则为 0。",
                "· Active discounts add together, cap at 90%, and round positive costs down to a minimum of 1. A Free Cast proc can reduce the cost to 0."));
        }

        if (method.Summon)
        {
            lines.Add(PreviewText.L($"· 召唤：每队默认最多同时存在 {DefaultSummonCap} 个召唤单位。",
                $"· Summon: default cap of {DefaultSummonCap} active summons per team."));
        }

        // Elemental / reaction / family rules
        if (method.RequiredRoots != null && method.RequiredRoots.Count > 0)
        {
            lines.Add(PreviewText.L(
                "· 五行联动：战中存在 9 种五行反应（金火/水火/木火/金木等），集齐五行连锁会触发重置爆发。",
                "· Elemental Reactions: 9 elemental reactions exist in combat; 5-element chains trigger a full cycle reset."));
        }

        return string.Join("\n", lines);
    }
}
