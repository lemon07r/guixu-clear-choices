using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ClearChoices;
using Xgame.Application.Beasts;
using Xgame.Application.Combat;
using Xgame.Application.Contracting;
using Xgame.Application.Contracts;
using Xgame.Application.Crafting;
using Xgame.Application.Cultivation;
using Xgame.Application.Effects;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Application.World.Rootless;
using Xgame.Domain.Content;
using Xgame.Domain.Cultivation;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Content;

namespace ClearChoicesBench;

// Game 2.3.0: move books, debts and public-enemy orders, and what happens when a preview goes wrong.
internal static class UpgradeVerification
{
    public static void RunAll(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        VerifyDoorChoices(catalog, world, assert);
        VerifyMoveBooks(catalog, world, assert);
        VerifyObservers(catalog, world, assert);
        VerifyChanceHidden(catalog, world, assert);
        VerifyRolls(catalog, world, assert);
        VerifyShopContext(catalog, world, assert);
        VerifyRulesAsPlayed(catalog, world, assert);
        VerifyWearNotes(catalog, world, assert);
        RealRollVerification.Run(catalog, world, assert);
    }

    private static string Tip(JsonContentCatalog catalog, WorldSnapshot world, string kind, string option, WorldCharacter cast, IReadOnlyDictionary<string, string>? disabled = null)
    {
        EventTemplateDefinition template = catalog.Events.ForKind(kind)!;
        var choice = new PendingChoiceEvent(template.Title, template.Body, template.OptionList, template.Kind, FigurePersonId: cast.PersonId) with { Disabled = disabled };
        return RoadEventPreviewer.BuildPreviews(catalog, world, choice).GetValueOrDefault(option, "");
    }

    private static void VerifyDoorChoices(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [14] Game 2.3.0: Debts, Ransom & Public-Enemy Orders ===");
        world = WithPlayer(world, world.PlayerCharacter with { SpiritStones = 1000 });
        string me = world.PlayerPersonId;
        WorldCharacter npc = world.Characters.First(c => c.PersonId != me && c.IsAlive);

        WorldSnapshot owing = world with
        {
            Contracts = world.ContractList.Append(ContractService.NewLoan("loan.test", npc.PersonId, me, 300, catalog.LendingModel, world.PlayerLocationId, world.CurrentDate)).ToArray()
        };
        var paid = DebtService.RepayInPerson(owing, me, npc.PersonId);
        int left = paid.World.PlayerCharacter.SpiritStones;
        string pay = Tip(catalog, owing, "debt_at_door", "pay", npc);
        assert(paid.Paid && left < 1000 && pay.Contains($"−{1000 - left} (1000 → {left})"), $"Paying a debt should show what the game takes ({1000 - left}):\n{pay}");
        string refuse = Tip(catalog, owing, "debt_at_door", "refuse", npc);
        assert(refuse.Contains(PreviewText.Signed(catalog.LendingModel.RefusedCollectionAffinity)) && refuse.Contains("仍然欠着") && refuse.Contains("可能当场动手"), $"Refusing a debt:\n{refuse}");
        assert(Tip(catalog, world, "debt_at_door", "pay", npc).Contains("未预览"), "With no debt on record the preview must not invent a sum");

        string ransom = Tip(catalog, world, "ransom_at_door", "take", npc);
        assert(ransom.Contains("收到") && !ransom.Contains("交付灵石") && !ransom.Contains("对方"), $"The player receives the ransom, whoever pays it:\n{ransom}");

        string blocked = Tip(catalog, owing, "debt_at_door", "pay", npc, new Dictionary<string, string> { ["pay"] = "灵石不够" });
        assert(blocked.Length == 0, $"A blocked option needs no outcome:\n{blocked}");

        WorldCharacter leader = world.Characters.First(c => c.PersonId != me && c.IsAlive
            && world.Organizations!.Any(o => o.Kind == "sect" && o.Id == MembershipTags.Of(c, world.Organizations).OrganizationId));
        string sectId = MembershipTags.Of(leader, world.Organizations).OrganizationId;
        WorldSnapshot Hunted(int wins) => world with
        {
            Organizations = world.Organizations!.Select(o => o.Id != sectId ? o : o with
            {
                BloodDebts = new[]
                {
                    new SectBloodDebt(me, new[] { new SectBloodKill("victim", "某人", "弟子", 1, 3, world.CurrentDate, me) }, Array.Empty<SectBloodKill>(), Array.Empty<string>(),
                        SectDebtStatus.PublicEnemy, EnforcementWins: wins, Order: new EventCause(world.CurrentDate.Year, world.CurrentDate.Month, "test", me))
                }
            }).ToArray()
        };
        const string Door = "sect_enforcement_at_door";
        int price = SectPublicEnemyService.Price(Hunted(0), sectId);
        string settle = Tip(catalog, Hunted(0), Door, "pay", leader);
        assert(price > 0 && settle.Contains($"−{price} ") && settle.Contains("撤销"), $"Settling the order should cost {price}:\n{settle}");
        string first = Tip(catalog, Hunted(0), Door, "fight", leader), second = Tip(catalog, Hunted(1), Door, "fight", leader);
        assert(second.Contains("若告示尚未撤销"), $"Two deaths can't both lift and keep the order:\n{second}");
        WorldSnapshot full = Hunted(0) with { Organizations = Hunted(0).Organizations!.Select(o => o.Id == sectId ? o with { TreasuryStones = int.MaxValue - price + 1 } : o).ToArray() };
        full = WithPlayer(full, full.PlayerCharacter with { SpiritStones = price });
        string refused = Tip(catalog, full, Door, "pay", leader);
        assert(SectPublicEnemyService.Pay(full, catalog, sectId, onSpot: true).World.PlayerCharacter.SpiritStones == price && refused.Contains("公库已满") && !refused.Contains("撤销"), $"A full treasury refuses the payment:\n{refused}");
        assert(first.Contains("全数击败、无人逃脱") && first.Contains("死满两人") && first.Contains("再击退 1 拨") && second.Contains("告示撤销"), $"Squads left before the order is lifted:\n{first}\n{second}");
        assert(Tip(catalog, Hunted(1), Door, "retreat", leader).Contains("不算击退"), "A fighting retreat never lifts the order");
        assert(Tip(catalog, Hunted(0), Door, "back", leader) is var back && back.Contains("最长 12 个月") && back.Contains("仍有效"), $"Backing can end early:\n{back}");
        assert(Tip(catalog, world, Door, "pay", leader).Contains("未预览"), "With no order on record the preview must not invent a price");

        // A debtor who squares every debt, one who doesn't, and one who can't pay, against the game's own settlement.
        foreach (bool squares in new[] { true, false })
        foreach (string option in new[] { "loanrepay.receive", "loanrepay.waive" })
        {
            WorldCharacter debtor = npc with
            {
                SpiritStones = 5000,
                Personality = npc.Traits with { Rules = squares ? 1 : -1, Autonomy = 1 },
                Errand = new Errand("登门拜访", "home", npc.LocationId, world.CurrentDate, world.CurrentDate, world.CurrentDate, world.CurrentDate, Note: "来还钱")
            };
            WorldSnapshot lent = WithPlayer(world, debtor) with
            {
                Contracts = world.ContractList.Append(ContractService.NewLoan("loan.back", me, npc.PersonId, 300, catalog.LendingModel, world.PlayerLocationId, world.CurrentDate)).ToArray()
            };
            WorldSnapshot settled = squares
                ? AidVisitService.ReceiveSquared(lent, npc.PersonId, new RelationLedger()).World
                : AidVisitService.ReceiveRepayment(lent, npc.PersonId, option.EndsWith("waive", StringComparison.Ordinal), new RelationLedger(), catalog).World;
            int received = settled.PlayerCharacter.SpiritStones - 1000;
            string tip = string.Join("\n", SettlementPreviewer.Describe(option, lent, catalog, debtor, "loan_repay_at_door").Select(r => r.Label + " " + r.Value));
            int gift = squares ? 30 : 0;
            assert(received > 300 - 1 && tip.Contains($"+{received - gift} ") && tip.Contains("谢礼") == squares && (!squares || tip.Contains($" {gift} 灵石")) && tip.Contains("分文不付"),
                $"{option}, squares={squares}: the game pays {received}:\n{tip}");
        }

        // Leaving a relative to someone who can't reach their enemy is a certain abduction; the ordinary kind is rolled.
        WorldCharacter kin = world.Characters.Last(c => c.PersonId != me && c.PersonId != npc.PersonId && c.IsAlive);
        string Leave(KinIntrusionKind kind) => string.Join("\n", SettlementPreviewer.Describe("kin_intrusion.leave", world, catalog, npc, "kin_intrusion_at_door",
            new PendingKinIntrusion(npc.PersonId, kin.PersonId, kind, world.PlayerLocationId, world.CurrentDate)).Select(r => r.Label + r.Value));
        assert(Leave(KinIntrusionKind.DisplacedHostage).Contains("会被扣下") && Leave(KinIntrusionKind.Hostage).Contains("看运气"), $"Leaving kin:\n{Leave(KinIntrusionKind.DisplacedHostage)}");
        EventTemplateDefinition intrusion = catalog.Events.ForKind("kin_intrusion_at_door")!;
        string leaveId = intrusion.OptionList.Single(o => o.SettlementOwner == "kin_intrusion.leave").Id;
        string door = RoadEventPreviewer.BuildPreviews(catalog, world, new PendingChoiceEvent(intrusion.Title, intrusion.Body, intrusion.OptionList, intrusion.Kind, FigurePersonId: npc.PersonId,
            Identity: new PendingKinIntrusion(npc.PersonId, kin.PersonId, KinIntrusionKind.DisplacedHostage, world.PlayerLocationId, world.CurrentDate)))[leaveId];
        assert(door.Contains("会被扣下"), $"The door choice carries the intrusion in its identity:\n{door}");

        // One broken option must not cost the others their previews.
        EventTemplateDefinition debt = catalog.Events.ForKind("debt_at_door")!;
        EventOptionDefinition broken = debt.OptionList[0] with { Id = "broken", Effects = new List<EffectInstruction> { null! } };
        var mixed = RoadEventPreviewer.BuildPreviews(catalog, owing, new PendingChoiceEvent(debt.Title, debt.Body, debt.OptionList.Prepend(broken).ToArray(), debt.Kind, FigurePersonId: npc.PersonId));
        assert(mixed["broken"].Contains("未预览") && mixed["pay"].Contains("1000 →"), $"Broken option next to a working one:\n{string.Join("\n--\n", mixed.Values)}");

        // Choices the game wires up in its own code carry no effects at all.
        var side = RoadEventPreviewer.BuildPreviews(catalog, world, new PendingChoiceEvent("选边", "", new[] { new EventOptionDefinition("jinyuan.cull", "站这边", null, "", ""), new EventOptionDefinition("jinyuan.demon", "替魔族办事", null, "", "") }, "jinyuan_side_at_door", FigurePersonId: npc.PersonId));
        assert(side.Count == 2 && side.Values.All(t => t.Contains("未预览")), $"Options settled elsewhere say so: {side.Count}");

        foreach (string kind in new[] { "debt_at_door", Door, "ransom_at_door" })
        {
            PreviewText.ForceEnglish = true;
            foreach (EventOptionDefinition option in catalog.Events.ForKind(kind)!.OptionList.Where(o => o.SettlementOwner.Length > 0))
            {
                IEnumerable<EffectDescriber.PreviewEntry> rows = SettlementPreviewer.Describe(option.SettlementOwner, kind == Door ? Hunted(0) : owing, catalog, kind == Door ? leader : npc, kind);
                string text = string.Join("\n", rows.Select(r => r.Label + r.Value)).Replace(leader.Profile.Name, "").Replace(npc.Profile.Name, "");
                assert(!text.Any(c => c is >= '\u4e00' and <= '\u9fff'), $"English text for {option.SettlementOwner} has Chinese left in it:\n{text}");
            }
            PreviewText.ForceEnglish = false;
        }
        Console.WriteLine("  PASS: debt sum vs game settlement, ransom direction, blocked options, order price and squads left, ZH/EN.");
    }

    private static void VerifyMoveBooks(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [15] Game 2.3.0: One Move per Book ===");
        ItemDefinition[] books = catalog.Items.All.Where(i => i.Knowledge?.CombatMethodId is { Length: > 0 }).ToArray();
        ItemDefinition book = books.First(b => catalog.CombatMethods.Any(m => m.Id == b.Knowledge!.CombatMethodId));
        string move = book.Knowledge!.CombatMethodId;
        CombatMethodDefinition art = catalog.CombatMethods.First(m => m.Id == move);
        string Details(WorldSnapshot w, bool shop) => BuildAndGearPreviewer.BuildItemDeepDetails(catalog, w, book, new ItemStack(book.Id, 1), shop);

        assert(Details(world, shop: true).Length == 0, $"A book you neither own nor started adds nothing:\n{Details(world, shop: true)}");
        WorldSnapshot owned = WithPlayer(world, ItemOperations.Grant(world.PlayerCharacter, book.Id, 1));
        assert(Details(owned, shop: true).Contains("已有同一本") && !Details(owned, shop: false).Contains("已有同一本"), "Only goods on sale can be duplicates of the copy in the bag");

        int total = BookRetreatService.StudyReadingDays(ArtLearning.StudyDays(art));
        WorldSnapshot Read(WorldSnapshot w, string key, int days) => WithPlayer(w, w.PlayerCharacter with
        {
            Methods = w.PlayerCharacter.MethodsOrEmpty with { BookReadingDays = new Dictionary<string, int> { [key] = days } }
        });
        assert(Details(Read(owned, move + "|0", 3), shop: false).Contains($"约 {Math.Max(1, 300 / total)}%"), $"Study progress:\n{Details(Read(owned, move + "|0", 3), shop: false)}");

        WorldSnapshot known = WithPlayer(Read(owned, move + "|0", 3), ArtLearning.WithArt(Read(owned, move + "|0", 3).PlayerCharacter, ArtLearning.Mastered(art)));
        assert(Details(known, shop: true).Length == 0, "The game already marks a learned move");

        // A save from before the split keeps the days read on a layered book; the game's own migration moves them to its first move.
        MethodInfo rewrite = typeof(JsonContentCatalog).Assembly.GetType("Xgame.Infrastructure.Persistence.BookSplitMigration")!.GetMethod("Rewrite")!;
        const string Old = """{"characters":[{"personId":"p","realm":"炼气","methods":{"books":[],"bookReadingDays":{"book.fire.1|2":7}}}]}""";
        JsonNode migrated = JsonNode.Parse((byte[])rewrite.Invoke(null, new object[] { Encoding.UTF8.GetBytes(Old) })!)!;
        var days = migrated["characters"]![0]!["methods"]!["bookReadingDays"]!.AsObject();
        string key = days.Single().Key;
        ItemDefinition old = books.First(b => key == b.Knowledge!.CombatMethodId + "|0");
        string resumed = BuildAndGearPreviewer.BuildItemDeepDetails(catalog, Read(world, key, days[key]!.GetValue<int>()), old, new ItemStack(old.Id, 1), shopGood: false);
        assert(resumed.Contains("参悟进度：约 "), $"Migrated reading days ({days.ToJsonString()}) should show on {old.Id}:\n{resumed}");

        // LearnBook teaches every move the realm allows; the preview has to name exactly those.
        int taught = 0;
        var effects = new EffectSettlementService(catalog);
        WorldSnapshot reader = WithPlayer(world, world.PlayerCharacter with { Realm = "炼气", RealmStage = 1 });
        foreach (MethodBookDefinition set in catalog.MethodBooks.All)
        {
            var effect = new EffectInstruction(EffectType.LearnBook) { BookId = set.Id };
            string row = string.Join("\n", EffectDescriber.DescribeEffects(reader, catalog, new[] { effect }, null, null, null, null, false, false).Select(e => e.Label + " " + e.Value));
            WorldSnapshot after = effects.Apply(reader, reader.PlayerPersonId, new[] { effect }).World;
            string[] learned = ArtLearning.ArtsOf(after.PlayerCharacter).Where(a => !ArtLearning.CanUse(reader.PlayerCharacter, a.MethodId))
                .Select(a => catalog.MethodBooks.FindMove(a.MethodId)?.DisplayName ?? a.MethodId).ToArray();
            taught += learned.Length;
            assert(learned.Length == 0 ? !row.Contains("习得招式") : learned.All(row.Contains), $"{set.Id} teaches [{string.Join(", ", learned)}] but the preview says:\n{row}");
        }
        assert(taught > 0, "No set taught anything, so the LearnBook check proved nothing");
        Console.WriteLine($"  PASS: {books.Length} move books; duplicates, study progress, migrated progress, {taught} moves taught by sets.");
    }

    public class ThrowingCatalog : DispatchProxy
    {
        public IContentCatalog Inner = null!;
        public Func<Exception>? Fail;

        protected override object? Invoke(MethodInfo? method, object?[]? args) =>
            Fail != null && method!.Name == "get_Mainline" ? throw Fail() : method!.Invoke(Inner, args);
    }

    private static void VerifyObservers(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [16] Observers, Re-entry, Exceptions & Cancellation ===");
        int heard = 0;
        Action<string, long> cash = (_, _) => heard++;
        Action<string, string, string, long> balance = (_, _, _, _) => heard++;
        Action<string, string, object?> facade = (_, _, _) => heard++;
        Action<string> text = _ => heard++;
        Action<string, Exception> fault = (_, _) => heard++;
        bool Kept() => CashLedger.Sink == cash && BalanceProbe.Sink == balance && MainlineService.FacadeObserved == facade
            && MainlineService.MissingSceneObserved == text && MainlineService.MissingTextObserved == text
            && MainlineService.QiyuHookFaulted == fault && CombatService.MinorCombatantObserved == text;

        MainlinePrompt prompt = MainlineService.GetPrompt(world, catalog)!;
        MainlineOption option = prompt.Options.First(o => o.Enabled && !o.Exit);
        string normal = MainlinePreviewer.BuildPreview(world, catalog, prompt, option);
        string plainAct = JsonSerializer.Serialize(MainlineService.Act(world, catalog, prompt.Id, option.Id).World);
        try
        {
            CashLedger.Sink = cash;
            BalanceProbe.Sink = balance;
            MainlineService.FacadeObserved = facade;
            MainlineService.MissingSceneObserved = MainlineService.MissingTextObserved = CombatService.MinorCombatantObserved = text;
            MainlineService.QiyuHookFaulted = fault;

            assert(MainlinePreviewer.BuildPreview(world, catalog, prompt, option) == normal && heard == 0 && Kept(), $"A preview reached {heard} observer call(s) or lost one");

            var content = DispatchProxy.Create<IContentCatalog, ThrowingCatalog>();
            var proxy = (ThrowingCatalog)(object)content;
            proxy.Inner = catalog;
            foreach (Exception error in new Exception[] { new InvalidOperationException("boom"), new OperationCanceledException() })
            {
                bool muted = false;
                proxy.Fail = () =>
                {
                    muted = CashLedger.Sink == null && BalanceProbe.Sink == null && MainlineService.FacadeObserved == null
                        && MainlineService.MissingSceneObserved == null && MainlineService.MissingTextObserved == null
                        && MainlineService.QiyuHookFaulted == null && CombatService.MinorCombatantObserved == null;
                    return error;
                };
                bool threw = ChoiceTooltipPatches.MainlineTips(world, content, prompt)[option.Id].Contains("未预览");
                assert(threw && muted && heard == 0 && Kept(), $"{error.GetType().Name} inside a preview: says not previewed={threw}, all muted during={muted}, heard={heard}, all restored={Kept()}");
            }

            assert(ChoiceTooltipPatches.MainlineTips(world, catalog, prompt)[option.Id] == normal && heard == 0, $"Opening a dialogue reached {heard} observer call(s)");

            // Scopes that end out of order, and a preview running while the game acts on another thread.
            var first = new QuietScope();
            var second = new QuietScope();
            first.Dispose();
            assert(MainlineService.FacadeObserved == null, "The inner scope still has to mute after the outer one ended");
            int elsewhere = 0;
            MainlineService.FacadeObserved = (_, _, _) => System.Threading.Interlocked.Increment(ref elsewhere);
            var acting = new System.Threading.Thread(() => MainlineService.Act(world, catalog, prompt.Id, option.Id));
            acting.Start();
            acting.Join();
            assert(elsewhere > 0 && MainlineService.FacadeObserved == null, $"The game on another thread must keep its observers during a preview: {elsewhere} call(s)");
            second.Dispose();
            assert(MainlineService.FacadeObserved != null, "An observer set during a preview must survive it");
            MainlineService.FacadeObserved = facade;
            System.Threading.Tasks.Parallel.For(0, 8, _ => MainlinePreviewer.BuildPreview(world, catalog, prompt, option));
            assert(heard == 0 && Kept(), $"Overlapping previews on several threads: heard={heard}, kept={Kept()}");

            // One observer that can't be muted: nothing that could reach it may run, but plain facts still show.
            var harmony = new HarmonyLib.Harmony("clear.choices.bench");
            harmony.Unpatch(HarmonyLib.AccessTools.PropertyGetter(typeof(MainlineService), nameof(MainlineService.FacadeObserved)), HarmonyLib.HarmonyPatchType.Prefix, harmony.Id);
            try
            {
                QuietScope.Apply(harmony, new MethodBase?[] { null });
                WorldSnapshot recall = RecollectionService.Begin(world);
                string Recall(string beat, string pick) => MainlinePreviewer.BuildPreview(recall, catalog, new MainlinePrompt("recall:" + beat, "", "", Array.Empty<MainlineOption>()), new MainlineOption(pick, pick, true));
                string story = ChoiceTooltipPatches.MainlineTips(world, catalog, prompt)[option.Id], generic = Recall("other", "other"), cliff = Recall("yabian", "climb");
                var card = new MainlineOption("card", "", true, SwordSpecial: new SwordSpecialView(catalog.Affixes.TakeableBy("gear").First(), 1.0));
                assert(!MainlinePreviewer.BuildPreview(world, catalog, new MainlinePrompt("rl.sword.grow", "", "", new[] { card }), card).Contains("未预览") && heard == 0, "A sword card needs no dry run, so it still shows");
                assert(!QuietScope.Hooked && heard == 0 && story.Contains("未预览") && generic.Contains("未预览") && cliff.Contains("60%"), $"Failed observer hook: heard={heard}\n{story}\n{generic}\n{cliff}");
            }
            finally
            {
                QuietScope.Apply(harmony);
            }
            assert(QuietScope.Hooked && MainlinePreviewer.BuildPreview(world, catalog, prompt, option) == normal && heard == 0, "Previews return once the hooks install");

            // An observer that asks for a preview while the game is acting must neither recurse nor change the action.
            int nested = 0;
            facade = (_, _, _) =>
            {
                heard++;
                if (MainlinePreviewer.BuildPreview(world, catalog, prompt, option) == normal) nested++;
            };
            MainlineService.FacadeObserved = facade;
            string acted = JsonSerializer.Serialize(MainlineService.Act(world, catalog, prompt.Id, option.Id).World);
            assert(acted == plainAct && nested > 0 && nested == heard && Kept(), $"Re-entrant preview: nested={nested}, heard={heard}, same world={acted == plainAct}");
        }
        finally
        {
            CashLedger.Sink = null;
            BalanceProbe.Sink = null;
            MainlineService.FacadeObserved = null;
            MainlineService.MissingSceneObserved = MainlineService.MissingTextObserved = CombatService.MinorCombatantObserved = null;
            MainlineService.QiyuHookFaulted = null;
        }
        Console.WriteLine("  PASS: 7 observers silent during previews and restored after errors, cancellation and re-entry.");
    }

    private static void VerifyChanceHidden(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [17] Coming Rolls Stay Hidden ===");
        // Buying the old ledger opens a pouch rolled from the world seed the moment you choose.
        const string Offer = "qiyu.old_ledger.offer";
        WorldSnapshot shop = PurityVerification.Open(catalog, world, catalog.Mainline.QiyuList.First(q => q.Id == "old_ledger"))!;
        MainlinePrompt? prompt = MainlineService.FindPrompt(shop, catalog, Offer);
        MainlineOption? buy = prompt?.Options.FirstOrDefault(o => o.Id == "buy" && o.Enabled);
        assert(buy != null, $"The ledger offer should be open: {prompt?.Id} [{string.Join(", ", prompt?.Options.Select(o => o.Id + o.Enabled) ?? Array.Empty<string>())}]");
        if (buy == null) return;
        WorldSnapshot Seeded(int i) => shop with { WorldSeed = i * 7919 };
        string Pouch(int i) => JsonSerializer.Serialize(MainlineService.Act(Seeded(i), catalog, Offer, "buy").World.LootContainerList);
        assert(Enumerable.Range(1, 6).Select(Pouch).Distinct().Count() > 1, "The pouch no longer depends on the seed, so this check proves nothing");
        string[] tips = Enumerable.Range(0, 200).Select(i => MainlinePreviewer.BuildPreview(Seeded(i), catalog, prompt!, buy)).Distinct().ToArray();
        assert(tips.Length == 1 && tips[0].Contains("灵石"), $"The preview gives the coming roll away, or lost the price:\n{string.Join("\n--\n", tips)}");
        Console.WriteLine("  PASS: the same choice reads the same under 200 seeds while the real result differs.");
    }

    private static void VerifyRolls(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [18] Rolls Are Noticed and Never Touched ===");
        const string Price = "price", Prize = "prize", Luck1 = "看运气";
        static int Seed(WorldSnapshot w, string id) => DeterministicRng.DeriveSeed(w.WorldSeed, "bench-luck", id);
        static Random Stream(WorldSnapshot w, string id) => DeterministicRng.CreateStream(w.WorldSeed, "bench-luck", id);
        static Luck.Outcome Won(bool won) => new(true, won ? Price + "\n" + Prize : Price);
        WorldSnapshot[] worlds = Enumerable.Range(0, 200).Select(i => world with { WorldSeed = i * 7919 }).ToArray();

        // Whatever the real world will roll, and however likely the result, the player reads the same text.
        foreach (int pct in new[] { 1, 50, 90, 99, 100 })
        {
            Func<WorldSnapshot, Luck.Outcome?> stream = x => Won(Stream(x, "a").Next(100) < pct), seed = x => Won((uint)Seed(x, "b") % 100u < pct), raw = x => Won((uint)(x.WorldSeed * 397) % 100u < pct);
            foreach (var roll in new[] { stream, seed, raw })
            {
                string[] tips = worlds.Select(w => Luck.Agreed(w, roll)!).Distinct().ToArray();
                assert(tips.Length == 1 && (roll == raw || tips[0].Contains(Luck1)) && tips[0].Contains(Price), $"{pct}% roll: {tips.Length} texts for {worlds.Length} real seeds:\n{string.Join("\n--\n", tips)}");
                assert(pct is 1 or 100 || worlds.Select(w => roll(w)).Distinct().Count() == 2, $"{pct}% roll never varied, so this proves nothing");
            }
            string[] flips = worlds.Select(w => Luck.Agreed(w, x => new Luck.Outcome(Stream(x, "d").Next(100) < pct, Price))!).Distinct().ToArray();
            assert(flips.Length == 1 && flips[0].Contains(Luck1), $"{pct}% chance to work at all: {flips.Length} texts");
            // Read straight from the seed, where the hook can't see it. Seed 100 makes even the 1% roll succeed.
            string?[] unseen = worlds.Append(world with { WorldSeed = 100 }).Select(w => Luck.Agreed(w, x => new Luck.Outcome((uint)(x.WorldSeed * 397) % 100u < pct, Price))).Distinct().ToArray();
            assert(unseen.Length == 1, $"{pct}% chance to work, unseen by the hook: {unseen.Length} texts");
        }
        assert(!Luck.Agreed(world, w => new Luck.Outcome(Stream(w, "d").Next(100) < 50, Price))!.Contains(Price), "Nothing holds when the choice itself can fail");
        assert(Luck.Agreed(world, _ => throw new InvalidOperationException("bench")) == null, "A choice that can't be compared must not be claimed");
        assert(Luck.Agreed(world, _ => Won(true)) == Won(true).Text, "A choice without rolls needs no note");
        bool real = false;
        assert(Luck.Agreed(world, w => { real |= w.WorldSeed == world.WorldSeed; return new Luck.Outcome(false, Price); }) == null && !real, "A choice that fails in every trial isn't previewed, and never runs in the real world");

        int runs = 0;
        string Taste() => Luck.Agreed(world, w => { runs++; TasteRules.Of(w.WorldSeed, "bench-taste"); return Won(true); })!;
        string once = Taste();
        assert(once.Contains(Luck1) && Taste() == once && runs == 12, $"A roll the game remembers from an earlier preview is still a roll ({runs} runs)");

        runs = 0;
        Luck.Agreed(world, _ => { runs++; return Won(true); });
        int plain = runs;
        runs = 0;
        try
        {
            Luck.Hooked = false;
            string blind = Luck.Agreed(world, _ => { runs++; return Won(true); })!;
            assert(plain == 2 && runs == 6 && blind.Contains(Luck1), $"Without the hook every choice counts as rolled: {plain} and {runs} runs");
        }
        finally
        {
            Luck.Hooked = true;
        }

        // What the game gets back is the real thing, during a preview and for anything that outlives it.
        int[] Draw(Random r) => Enumerable.Range(0, 100).Select(_ => r.Next(1000)).ToArray();
        WorldSnapshot? keptFrom = null;
        Random? kept = null;
        int elsewhere = 0;
        string other = Luck.Agreed(world, _ =>
        {
            var thread = new System.Threading.Thread(() => elsewhere = Seed(world, "thread"));
            thread.Start();
            thread.Join();
            return Won(true);
        })!;
        assert(elsewhere == Seed(world, "thread") && !other.Contains(Luck1), "Rolls on another thread don't belong to this preview");
        Luck.Agreed(world, w => { kept = Stream(keptFrom = w, "kept"); return Won(true); });
        assert(kept!.GetType() == typeof(Random) && Draw(kept).SequenceEqual(Draw(Stream(keptFrom!, "kept"))), "A stream kept from a preview must be the game's own");

        AffixEntry affix = catalog.Affixes.TakeableBy("gear").First();
        var sword = new MainlineOption("affix." + affix.Id, affix.Name, true, SwordSpecial: new SwordSpecialView(affix, 1.0));
        string grown = MainlinePreviewer.BuildPreview(world, catalog, new MainlinePrompt("rl.sword.grow", "", "", new[] { sword }), sword);
        assert(grown.Contains(affix.Name) && !grown.Contains(Luck1), $"The sword's offered trait is already known:\n{grown}");

        EventTemplateDefinition beast = catalog.Events.ForKind("travel_encounter")!;
        int varied = 0;
        foreach (BeastSpecies species in catalog.BeastCatalog.Species.Where(b => b.MinStage < b.MaxStage))
        foreach (int stage in new[] { 1, 2, 3 })
        {
            WorldSnapshot even = WithPlayer(world, world.PlayerCharacter with { Realm = species.Realm, RealmStage = stage });
            string Avoid(int i) => RoadEventPreviewer.BuildPreviews(catalog, even with { WorldSeed = i * 7919 },
                new PendingChoiceEvent(beast.Title, "", beast.OptionList, beast.Kind, Identity: new TravelEncounter(species, 1)))["avoid"];
            string[] tips = Enumerable.Range(0, 12).Select(Avoid).Distinct().ToArray();
            if (tips[0].Contains("修为较低")) varied++;
            assert(tips.Length == 1, $"Escaping {species.Id} gives its hidden stage away:\n{string.Join("\n--\n", tips)}");
        }
        assert(varied > 0, "No beast is close enough in strength to test the escape chance");
        Console.WriteLine($"  PASS: rolls noted, game streams untouched; {varied} beast match-ups depend on the beast's stage and say so.");
    }

    private static string English(Func<string> build)
    {
        PreviewText.ForceEnglish = true;
        try { return build(); }
        finally { PreviewText.ForceEnglish = false; }
    }

    // Each expected number comes from playing the choice through the game's own code, not from the previewer's formula.
    private static void VerifyRulesAsPlayed(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [21] Displayed Rules Match the Game's Own Results ===");
        WorldCharacter player = world.PlayerCharacter;
        CultivationModelDefinition model = catalog.CultivationModel;

        // Fortunes: what the affix is worth now and after taking the Fortune, in the affix's own units.
        ItemDefinition robe = catalog.Items.All.First(i => i.Equipment != null && i.Tier == 1 && !ArtifactRules.IsArtifact(i) && !SwordGearRules.IsSword(i));
        int offers = 0;
        foreach (AffixEntry entry in catalog.Affixes.TakeableBy("acquired").Where(e => e.CombatIds.Any() && e.Allows("gear")))
        {
            var piece = new ItemStack(robe.Id, 1, EntryId: "worn.test", Quality: 2, Affix: new GearAffix(entry.Id, 1000));
            WorldCharacter wearing = player with { Gear = new[] { new EquippedItem(new[] { "slot.test" }, piece) } };
            WorldCharacter taken = RealmFormService.Settle(catalog.CharacterFortunePool, wearing, entry, "breakthrough", "");
            string Worth(WorldCharacter who) => AffixTableDefinition.ValueText(entry, AffixStackRules.Of(who, catalog.Affixes, catalog.Items).Single(h => h.Entry.Id == entry.Id).Factor);
            string note = BuildAndGearPreviewer.BuildAcquiredAffixNotes(entry, catalog.Affixes, wearing, catalog.Items);
            assert(note.Contains($"{Worth(wearing)} → {Worth(taken)}"), $"{entry.Id} is worth {Worth(wearing)} now and {Worth(taken)} once taken, but the offer says:\n{note}");
            offers++;
        }
        assert(offers > 20, $"Only {offers} Fortunes overlap with gear, so the check proved little");

        // Innate traits: every claim about quality tiers and lifespan.
        foreach (FortuneTraitDefinition trait in catalog.CharacterFortunePool.Purchasable)
        {
            string notes = string.Join("\n", BuildAndGearPreviewer.BuildInnateNotes(trait, model));
            WorldCharacter born = player with { Profile = player.Profile with { InnatePanel = trait.Effects.GroupBy(e => e.Target).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount)) } };
            bool lifts = BreakthroughFormRules.TierShiftOf(born) > 0;
            assert(notes.Contains("成色") == lifts, $"{trait.Id} {(lifts ? "raises" : "doesn't raise")} the breakthrough quality:\n{notes}");
            if (lifts)
            {
                var claim = System.Text.RegularExpressions.Regex.Match(notes, @"(\d+) 分即为「(.)」");
                assert(claim.Success && BreakthroughFormRules.TierOf(born, model.BreakthroughForm, int.Parse(claim.Groups[1].Value)).Name == claim.Groups[2].Value, $"{trait.Id}: wrong example:\n{notes}");
            }
            assert(!notes.Contains("寿元") && !notes.Contains("效率"), $"{trait.Id}: the game's summary already says this correctly:\n{notes}");
        }

        // All five roots are needed only to leave Soul Formation.
        string root = BuildAndGearPreviewer.BuildRootChipTooltip(catalog.CharacterFortunePool.SpiritualRoots.First(), player, known: true);
        string[] blocked = model.Realms.Select(r => r.Id).Where(id => CultivationService.FiveElementGap(player with { Realm = id, Profile = player.Profile with { SpiritualRootIds = new[] { "fire" } } }).Length > 0).ToArray();
        assert(blocked.SequenceEqual(new[] { "化神" }) && root.Contains("化神") && !root.Contains("金丹"), $"Missing roots block leaving [{string.Join(", ", blocked)}], but the chip says:\n{root}");

        // Soul Formation cards: the game explains the card itself, so only the conditions for each insight are added.
        RealmCoreView view = RealmCoreService.View(world, player, catalog);
        string soul = ProgressionPreviewer.BuildSpiritStrokeTooltip(view, new RealmStrokeCard("refine", "凝练元神", "", true), catalog, player, world);
        string soulEn = English(() => ProgressionPreviewer.BuildSpiritStrokeTooltip(view, new RealmStrokeCard("clan", "坐镇一方", "", true), catalog, player, world));
        assert(!soul.Contains("有误") && !soul.Contains("散给族人") && !soul.Contains("在世至亲") && RealmCoreRules.Insights.All(i => soul.Contains(RealmCoreRules.InsightName(i))), $"Soul card:\n{soul}");
        assert(!soulEn.Contains("Vanilla") && !soulEn.Contains("Severing") && !soulEn.Contains("living close"), $"Soul card (EN):\n{soulEn}");
        foreach (string stale in new[] { "原版", "散给族人", "Vanilla" })
        {
            string cards = ProgressionPreviewer.BuildGoldenStrokeTooltip(view, new RealmStrokeCard("vigor", "", "", true), model)
                + ProgressionPreviewer.BuildInfantStrokeTooltip(view, new RealmStrokeCard("vigor", "", "", true), model, null, null);
            assert(!cards.Contains(stale), $"The game no longer has the text this corrects ({stale}):\n{cards}");
        }

        // Gifts: every number shown has to be the one the game's formula gives.
        PlayerGiftGoodwillDefinition gift = catalog.PlayerGoodwillModel.Gift!;
        string Gift() => WorldSystemPreviewer.BuildGiftFormulaNote(catalog);
        string given = Gift(), givenEn = English(Gift);
        ItemDefinition pill = catalog.Items.All.First(i => i.Category == "pill" && i.Rarity is not ("rare" or "wonder"));
        assert(gift.GiftValue(0, pill, false) == gift.Base.Level * gift.CraftedFactor && !given.Contains("亲手") && !givenEn.Contains("self-crafted"), $"A bought pill counts as finished goods too:\n{given}\n{givenEn}");
        foreach (string number in new[] { $"+{gift.Base.Above}", $"+{gift.Base.Level}", $"+{gift.Base.BelowOne}", $"×{gift.CraftedFactor}", $"×{gift.RarityFactor["wonder"]}", $"×{GiftBundle.Factor(1):0.##}", $"{GiftBundle.DecayDays}" })
        {
            assert(given.Contains(number) && givenEn.Contains(number), $"Gift note misses {number}:\n{given}\n{givenEn}");
        }

        // Play gifts that add nothing, a normal one, and two disliked ones, then compare what the repeat rule counted.
        var service = new InteractionOutcomeService(catalog);
        WorldCharacter other = world.Characters.First(c => c.PersonId != player.PersonId && c.IsAlive);
        WorldCharacter high = other with { Realm = catalog.CultivationModel.Realms[5].Id, RealmStage = 1 };
        GiftAssessment Assess(WorldCharacter who, ItemDefinition item) => GiftRules.Assess(who, item.Id, catalog, world.WorldSeed);
        ItemDefinition dull = catalog.Items.All.First(i => i.Tier == 1 && !i.IsBound && !gift.IsCrafted(i) && Assess(high, i) is { Disliked: false, Urgent: false } a && gift.GiftValue(a.RealmGap, i, a.Liked) == 0);
        (WorldCharacter hater, ItemDefinition hated) = world.Characters.Where(c => c.PersonId != player.PersonId && c.IsAlive)
            .SelectMany(c => catalog.Items.All.Where(i => !i.IsBound && i.Tier == 1 && Assess(c, i).Disliked).Take(1).Select(i => (c, i))).First();
        int Affinity(RelationLedger ledger, WorldCharacter who) => ledger.State(who.PersonId, player.PersonId).AffinityValue;
        int Counted(RelationLedger ledger, WorldCharacter who) => GiftBundle.RecentCount(ledger, who.PersonId, player.PersonId, world.CurrentDate);
        void Give(RelationLedger ledger, WorldCharacter who, ItemDefinition item, bool counted = false) =>
            service.RecordGift(ledger, MessageLedger.FromSnapshot(world.Messages, new MessagePropagationService()), world.CurrentDate, player.PersonId, who, item.Id, world.WorldSeed, player.PersonId, player, null, counted);
        RelationLedger played = RelationLedger.FromSnapshot(Array.Empty<WorldRelation>());
        Give(played, high, dull);
        Give(played, high, dull);
        bool dullCounts = Counted(played, high) > 0;
        Give(played, high, catalog.Items.All.First(i => !i.IsBound && Assess(high, i) is { Disliked: false } a && gift.GiftValue(a.RealmGap, i, a.Liked) > 0));
        assert(!dullCounts && Counted(played, high) == 1 && given.Contains("没加好感的不计") && givenEn.Contains("others don't count"), $"Gifts that add nothing {(dullCounts ? "" : "don't ")}count as repeats, {Counted(played, high)} counted:\n{given}\n{givenEn}");
        RelationLedger disliked = RelationLedger.FromSnapshot(Array.Empty<WorldRelation>());
        Give(disliked, hater, hated);
        Give(disliked, hater, hated, counted: true);
        assert(Affinity(disliked, hater) == gift.DislikedAffinity && Counted(disliked, hater) == 0 && given.Contains($"{gift.DislikedAffinity}，") && givenEn.Contains($"{gift.DislikedAffinity} instead"), $"Two disliked gifts at once cost {Affinity(disliked, hater)}:\n{given}\n{givenEn}");

        // The family insight: ask the game which ties count, ten of each.
        bool Family(RelationKind kind)
        {
            RelationKindEdge[] ties = world.Characters.Where(c => c.PersonId != player.PersonId).Take(10).Select(c => new RelationKindEdge(player.PersonId, c.PersonId, kind, world.CurrentDate)).ToArray();
            WorldSnapshot tied = WithPlayer(world, player with { KinRecords = null }) with { RelationKinds = ties };
            return SoulInsightService.Qualified(tied, tied.PlayerCharacter, catalog).Any(i => i.Id == "kin");
        }
        var counting = new[] { RelationKind.Spouse, RelationKind.BloodParent, RelationKind.BloodChild, RelationKind.Mentor, RelationKind.Disciple, RelationKind.BloodSibling, RelationKind.Sworn, RelationKind.CloseFriend }.Where(Family).ToArray();
        assert(counting.Length == 3 && soul.Contains("道侣、子女、徒弟合计") && !soul.Contains("等至亲") && !soulEn.Contains("close ties"), $"Ties that count: {string.Join(", ", counting)}, but the card says:\n{soul}\n{soulEn}");

        foreach (CombatMethodDefinition move in catalog.CombatMethods)
        {
            string tip = CombatPreviewer.BuildMethodExtraTooltip(catalog, player, move);
            if (tip.Contains("五行联动"))
            {
                assert(false, $"{move.Id}: the game has no general elemental chain:\n{tip}");
                break;
            }
        }
        Console.WriteLine($"  PASS: {offers} Fortune offers played through, innate traits, roots, soul cards, gifts and moves.");
    }

    // What a tooltip says about wearing a piece, against the verdict the game gives when the player tries to put it on.
    private static void VerifyWearNotes(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [22] Wearing Gear Above Your Realm ===");
        WorldCharacter player = world.PlayerCharacter with { Realm = "炼气", RealmStage = 1, Gear = Array.Empty<EquippedItem>() };
        ItemDefinition Gear(int tier) => catalog.Items.All.First(i => i.Equipment != null && i.Tier == tier && !ArtifactRules.IsArtifact(i) && !SwordGearRules.IsSword(i));
        ItemStack Piece(int tier, string maker = "", string refiner = "") => new(Gear(tier).Id, 1, EntryId: "piece.test", Quality: 2, RefinedById: refiner,
            Provenance: new[] { new ItemProvenanceStep("crafted", "recipe.test", world.CurrentDate, maker) });
        string Tip(WorldCharacter who, ItemStack stack, bool shop = false) => BuildAndGearPreviewer.BuildItemDeepDetails(catalog, WithPlayer(world, who), catalog.Items.Find(stack.ItemId)!, stack, shop);
        WorldCharacter arrayist = player with { Crafts = CraftState.Empty with { Tiers = new Dictionary<string, int> { ["阵法"] = 5 } } };

        string me = player.PersonId;
        DifficultyKnobs before = PlayerDifficulty.Knobs;
        string owner = PlayerDifficulty.PersonId;
        try
        {
            foreach (DifficultyKnobs knobs in new[] { before with { FreeOvertierGear = false, OvertierNeedsArrays = false }, before with { FreeOvertierGear = false, OvertierNeedsArrays = true }, before with { FreeOvertierGear = true } })
            {
                PlayerDifficulty.Set(me, knobs);
                foreach (WorldCharacter who in new[] { player, arrayist })
                foreach (int tier in new[] { 1, 2, 3, 5 })
                foreach (ItemStack stack in new[] { Piece(tier), Piece(tier, maker: me), Piece(tier, maker: "someone"), Piece(tier, refiner: me) })
                {
                    OvertierVerdict verdict = OvertierGearRules.VerdictOf(who, stack, catalog.Items, catalog.CultivationModel);
                    string tip = Tip(who, stack), en = English(() => Tip(who, stack));
                    bool own = stack.MadeBy(me) && tier > 1 && !knobs.FreeOvertierGear;
                    string expected = verdict switch
                    {
                        OvertierVerdict.NeedsRefining => $"须先炼化禁制 {OvertierGearRules.RefineDays} 日",
                        OvertierVerdict.ArraysShort => $"阵法须达 {tier} 品",
                        OvertierVerdict.Sealed => "现在炼化不开，穿不上",
                        _ => own ? "亲手所制，可直接穿戴" : ""
                    };
                    assert(expected.Length == 0 ? !tip.Contains("穿戴：") && !en.Contains("Wearing:") : tip.Contains(expected) && en.Contains("Wearing:"), $"Tier {tier}, {verdict}, own={own}: expected \"{expected}\":\n{tip}\n{en}");
                }
            }

            PlayerDifficulty.Set(me, before with { FreeOvertierGear = false, OvertierNeedsArrays = false });
            ItemStack found = Piece(3);
            assert(!Tip(player with { Gear = new[] { new EquippedItem(new[] { "slot.test" }, found) } }, found).Contains("穿戴："), "A piece you have on needs no note");

            // Raising a tier clears an earlier refinement but not your own authorship: play the upgrade, then ask the game.
            GearRefineDefinition rules = catalog.CraftModel.Refine!;
            foreach (var (stack, text) in new[] { (Piece(1, maker: me), "亲手所制，可直接穿戴"), (Piece(1), "须先炼化禁制"), (Piece(2, refiner: me), "穿不上") })
            {
                int tier = GearRefineRules.TierOf(stack, catalog.Items.Find(stack.ItemId));
                WorldCharacter holder = player with { Possessions = new[] { stack } };
                string tip = WorldSystemPreviewer.BuildTierUpWearNote(catalog, holder, stack.EntryId);
                ItemStack raised = Enumerable.Range(0, 500).Select(i => GearRefineRules.TierUpRoll(stack, catalog.Items.Find(stack.ItemId), 2, false, rules, new Random(i))).First(r => r.Succeeded).Stack with { RefinedById = "" };
                OvertierVerdict after = OvertierGearRules.VerdictOf(player, raised, catalog.Items, catalog.CultivationModel);
                assert(tip.Contains(text) && (after == OvertierVerdict.Free) == text.Contains("可直接"), $"Tier {tier} to {tier + 1} ends as {after}, expected \"{text}\":\n{tip}");
            }

            assert(WorldSystemPreviewer.BuildTierUpWearNote(catalog, player with { Possessions = new[] { Piece(5) } }, "piece.test").Length == 0, "A tier 5 piece can't go higher");

            var score = new ForgeScore(catalog.CraftModel.ForgeRules.QualityBands[2], 0, 0, 0, 0);
            string Forge(int tier, bool hired) => WorldSystemPreviewer.BuildForgeTooltip(catalog, new ForgePreview(true, "", "", 6, tier, tier, new[] { Gear(tier) }, null, true, score, null, new Dictionary<string, int>(), 1),
                Array.Empty<(string, int)>(), catalog.CraftModel.ForgeRules, "炼器", player, hired);
            assert(Forge(2, false).Contains("可直接穿戴") && Forge(2, true).Contains("须先炼化禁制") && !Forge(1, false).Contains("穿戴") && !Forge(1, true).Contains("穿戴"),
                $"Forging above your realm:\n{Forge(2, false)}\n{Forge(2, true)}\n{Forge(1, false)}");
        }
        finally
        {
            PlayerDifficulty.Set(owner, before);
        }
        Console.WriteLine("  PASS: tooltips agree with the game's verdict for found, own, commissioned and refined gear, and after upgrades.");
    }

    private static void VerifyShopContext(JsonContentCatalog catalog, WorldSnapshot world, Action<bool, string> assert)
    {
        Console.WriteLine("\n=== [19] Town Prices Only at a Town Shop ===");
        static T Blank<T>() where T : class
        {
            var made = (T)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(T));
            GC.SuppressFinalize(made);
            return made;
        }
        static void Set(object target, string field, object? value) => target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(target, value);

        LocationSlotDefinition shop = catalog.LocationInteriors.SelectMany(i => i.Slots).First(s => MarketRules.ShelfOf(world.ShopStocks, s).Count > 0);
        ItemDefinition item = catalog.Items.Find(MarketRules.ShelfOf(world.ShopStocks, shop)[0].ItemId)!;
        ScreenContext context = Blank<ScreenContext>() with { Content = catalog };
        string Details(ItemTooltip tooltip)
        {
            string text = "";
            WorldSystemPatches.BeforePresentItem(tooltip);
            WorldSystemPatches.AfterShopItemDetails(context, world, item, true, ref text);
            WorldSystemPatches.AfterPresentItem();
            return text;
        }
        var window = Blank<TradeWindow>();
        var tooltip = Blank<ItemTooltip>();
        Set(window, "_tooltip", tooltip);
        Set(window, "_slot", shop);
        WorldSystemPatches.AfterTradeBuilt(window);
        assert(Details(tooltip).Contains("商肆定价机制"), "The shop's own shelf should explain its price");
        assert(Details(Blank<ItemTooltip>()).Length == 0, "An auction or barter lot isn't priced by the town, even if a local shop sells the same item");
        Set(window, "_personId", "someone");
        assert(Details(tooltip).Length == 0, "Goods bought from a person aren't priced by the shop");
        Console.WriteLine("  PASS: shop shelf, auction or barter lot, and a person's goods, all for the same item.");
    }

    private static WorldSnapshot WithPlayer(WorldSnapshot world, WorldCharacter player) =>
        world with { Characters = world.Characters.Select(c => c.PersonId == player.PersonId ? player : c).ToArray() };
}
