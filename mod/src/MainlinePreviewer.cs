using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Contracts;
using Xgame.Application.Cultivation;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Application.World.Rootless;
using Xgame.Domain.Characters;
using Xgame.Domain.Content;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace ClearChoices;

public static class MainlinePreviewer
{
    public static string BuildPreview(
        WorldSnapshot? world,
        IContentCatalog content,
        MainlinePrompt prompt,
        MainlineOption option,
        TaskGuidanceView? beforeTasks = null)
    {
        if (world == null)
        {
            return string.Empty;
        }

        if (!option.Enabled)
        {
            return string.Empty;
        }

        if (option.Exit)
        {
            var lb = new PreviewText.LedgerBuilder();
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("选项", "Choice"), PreviewText.L("结束对话 (无数值变化)", "Ends conversation (no effect)"));
            return lb.Build();
        }

        if (prompt.Id.StartsWith("recall:", StringComparison.Ordinal))
        {
            return BuildRecollectionPreview(world, content, prompt.Id.Substring("recall:".Length), option.Id);
        }

        // Check if this is a dialogue-based road event
        string? sceneId = UiText.MainlineSceneId(prompt.Id);
        EventTemplateDefinition? roadTemplate = content.Events.ForKind(prompt.Id)
            ?? (sceneId != null ? content.Events.ForKind(sceneId) : null);
        if (roadTemplate != null && roadTemplate.HasDialogue)
        {
            string? speakerId = prompt.Turns?
                .Select(t => t.PersonId)
                .FirstOrDefault(id => !string.IsNullOrEmpty(id) && id != world.PlayerPersonId);
            var fakeChoice = GameCompat.Create<PendingChoiceEvent>(prompt.Title, "", roadTemplate.OptionList, roadTemplate.Kind)
                with { FigurePersonId = speakerId };
            var previews = RoadEventPreviewer.BuildPreviews(content, world, fakeChoice);
            return previews.TryGetValue(option.Id, out string? roadPreview) ? roadPreview : string.Empty;
        }

        // Item-pick choices open a sub-picker instead of settling immediately
        MainlineItemPick? pick = MainlineService.ItemPick(world, content, prompt.Id, option.Id);
        if (pick != null)
        {
            var lb = new PreviewText.LedgerBuilder();
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("操作", "Action"),
                PreviewText.L($"打开选物界面 ({PreviewText.T(pick.Title)})", $"Opens item picker ({PreviewText.T(pick.Title)})"));
            return lb.Build();
        }

        // Guarded zero-mutation dry-run of MainlineService.Act / RootlessMainlineService.Act
        var prevFacade = MainlineService.FacadeObserved;
        var prevMissingScene = MainlineService.MissingSceneObserved;
        var prevQiyuFault = MainlineService.QiyuHookFaulted;
        var prevMissingText = MainlineService.MissingTextObserved;
        try
        {
            MainlineService.FacadeObserved = null;
            MainlineService.MissingSceneObserved = null;
            MainlineService.QiyuHookFaulted = null;
            MainlineService.MissingTextObserved = null;

            MainlineActionResult? actResult = DryRunAct(world, content, prompt.Id, option.Id);
            if (actResult == null)
            {
                return string.Empty;
            }

            if (!actResult.Ok && IsUnknownPromptResult(world, content, prompt.Id, actResult.Line))
            {
                return string.Empty;
            }

            beforeTasks ??= TaskGuidanceService.Query(world, content);
            return FormatDiff(world, content, actResult, beforeTasks);
        }
        finally
        {
            MainlineService.FacadeObserved = prevFacade;
            MainlineService.MissingSceneObserved = prevMissingScene;
            MainlineService.QiyuHookFaulted = prevQiyuFault;
            MainlineService.MissingTextObserved = prevMissingText;
        }
    }

    private static bool IsUnknownPromptResult(WorldSnapshot world, IContentCatalog content, string promptId, string line)
    {
        bool useRootless = RootlessMainlineService.Enabled(world, content)
            && !MainlineService.IsSharedScene(promptId);
        MainlinePrompt? found = useRootless
            ? RootlessMainlineService.FindPrompt(world, content, promptId)
            : MainlineService.FindPrompt(world, content, promptId);
        if (found == null)
        {
            return true;
        }
        return string.IsNullOrWhiteSpace(line);
    }

    private static string BuildRecollectionPreview(
        WorldSnapshot world,
        IContentCatalog content,
        string beatId,
        string optionId)
    {
        var lb = new PreviewText.LedgerBuilder();
        lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
        RecollectionScriptDefinition? script = content.Mainline.Recollection;

        if (beatId == "yabian")
        {
            string herbId = script?.CliffHerbItemId ?? "";
            string herbName = herbId.Length > 0 ? PreviewText.ItemName(content, herbId) : PreviewText.L("悬崖灵草", "Cliff Herb");
            if (optionId == "climb")
            {
                int before = VitalsModel.CurrentVitality(world.PlayerCharacter, content.CultivationModel, content.CultivationMethods);
                int after = VitalsModel.CurrentVitality(
                    VitalsModel.TakeToll(world.PlayerCharacter, content.CultivationModel, RecollectionService.CliffFallVitalityPermille, content.CultivationMethods).Person,
                    content.CultivationModel, content.CultivationMethods);
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("采到 (60%)", "Picked (60%)"), $"{herbName} +×1");
                lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("滑落 (40%)", "Fell (40%)"),
                    PreviewText.L($"气血 −30% ({after - before} HP)", $"Vitality −30% ({after - before} HP)"));
                return lb.Build();
            }
            if (optionId == "rope")
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("耗时", "Time"), PreviewText.L("+1 日", "+1 day"));
                if (herbId.Length > 0)
                {
                    lb.Row(TooltipLedger.Tone.Gain, herbName, "+×1");
                }
                return lb.Build();
            }
            if (optionId == "leave")
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("无数值变化", "No mechanical effect"));
                return lb.Build();
            }
        }
        else if (beatId == "lukou")
        {
            if (optionId == "sell_some")
            {
                string goods = script?.GoodsItemId ?? "";
                int held = goods.Length > 0 ? ItemOperations.CountOf(world.PlayerCharacter, goods) : 0;
                int qty = held > 0 ? Math.Max(1, (int)Math.Floor(held * RecollectionService.SmilerTakesShare)) : 0;
                if (qty > 0)
                {
                    int baseVal = content.Items.Find(goods)?.BaseValueStones ?? 0;
                    int stones = Math.Max(1, (int)Math.Floor(baseVal * qty * RecollectionService.SmilerPriceShare));
                    lb.Row(TooltipLedger.Tone.Loss, PreviewText.ItemName(content, goods), $"−×{qty}");
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("灵石", "Spirit Stones"), $"+{stones}");
                }
                else
                {
                    lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("身上无药可卖", "No herbs to sell"));
                }
                if (ModConfig.Current.ShowHiddenDetails)
                {
                    lb.Tail(PreviewText.L(
                        "无隐藏标记/好感变化；村中分账固定为 9 灵石，回忆结束不带出背包。",
                        "No hidden flags or affinity changes; village share fixes stones at 9 on exit."));
                }
                return lb.Build();
            }
            if (optionId is "keep" or "tell")
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("无数值变化", "No mechanical effect"));
                if (ModConfig.Current.ShowHiddenDetails)
                {
                    lb.Tail(PreviewText.L(
                        "无隐藏标记、好感变动、药坡损耗或后续事件。",
                        "No hidden flags, affinity changes, slope depletion, or follow-up events."));
                }
                return lb.Build();
            }
        }
        else if (beatId == "insight" && optionId == "take")
        {
            EffectDefinition? eff = content.Effects.Find(RecollectionService.InsightEffectId);
            string name = eff != null ? PreviewText.T(eff.DisplayName) : PreviewText.L("悟性 +10%", "Insight +10%");
            lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("永久心得", "Permanent"), name);
            return lb.Build();
        }
        else if (beatId == "home")
        {
            lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("纯剧情对白，无数值变化", "Dialogue only (no mechanical effect)"));
            return lb.Build();
        }

        // Generic fallback for any other recollection beat
        var prevSink = CashLedger.Sink;
        try
        {
            CashLedger.Sink = null;
            var (afterWorld, _) = RecollectionService.Choose(world, content, beatId, optionId);
            return FormatDiff(world, content, new MainlineActionResult(afterWorld, true, ""));
        }
        catch
        {
            return string.Empty;
        }
        finally
        {
            CashLedger.Sink = prevSink;
        }
    }

    private static MainlineActionResult? DryRunAct(
        WorldSnapshot world,
        IContentCatalog content,
        string promptId,
        string optionId)
    {
        var prevSink = CashLedger.Sink;
        var prevBalanceSink = BalanceProbe.Sink;
        var prevFacade = MainlineService.FacadeObserved;
        var prevMissingScene = MainlineService.MissingSceneObserved;
        var prevQiyuFault = MainlineService.QiyuHookFaulted;
        var prevMissingText = MainlineService.MissingTextObserved;

        try
        {
            CashLedger.Sink = null;
            BalanceProbe.Sink = null;
            MainlineService.FacadeObserved = null;
            MainlineService.MissingSceneObserved = null;
            MainlineService.QiyuHookFaulted = null;
            MainlineService.MissingTextObserved = null;

            bool useRootless = RootlessMainlineService.Enabled(world, content)
                && !MainlineService.IsSharedScene(promptId);

            return useRootless
                ? RootlessMainlineService.Act(world, content, promptId, optionId)
                : MainlineService.Act(world, content, promptId, optionId);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"GUIXU_CLEAR_CHOICES_DRYRUN_SKIPPED ({promptId}/{optionId}): {ex.Message}");
            return null;
        }
        finally
        {
            CashLedger.Sink = prevSink;
            BalanceProbe.Sink = prevBalanceSink;
            MainlineService.FacadeObserved = prevFacade;
            MainlineService.MissingSceneObserved = prevMissingScene;
            MainlineService.QiyuHookFaulted = prevQiyuFault;
            MainlineService.MissingTextObserved = prevMissingText;
        }
    }

    public static string FormatDiff(
        WorldSnapshot before,
        IContentCatalog content,
        MainlineActionResult result,
        TaskGuidanceView? beforeTasks = null)
    {
        var lb = new PreviewText.LedgerBuilder();
        bool showHidden = ModConfig.Current.ShowHiddenDetails;

        if (!result.Ok)
        {
            lb.Group(PreviewText.L("结果预览", "Outcome Preview"));
            string reason = string.IsNullOrWhiteSpace(result.Line)
                ? PreviewText.L("条件未满足", "Condition not met")
                : PreviewText.T(result.Line);
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("无法执行", "Blocked"), reason);
            return lb.Build();
        }

        WorldSnapshot after = result.World;
        WorldCharacter bp = before.PlayerCharacter;
        WorldCharacter ap = after.PlayerCharacter;

        lb.Group(PreviewText.L("结果预览", "Outcome Preview"));

        // 1. Spirit Stones
        int stoneDelta = ap.SpiritStones - bp.SpiritStones;
        if (stoneDelta != 0)
        {
            lb.Row(stoneDelta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("灵石", "Spirit Stones"), PreviewText.Signed(stoneDelta));
        }

        // 2. Vitality
        int hpBefore = VitalsModel.CurrentVitality(bp, content.CultivationModel, content.CultivationMethods);
        int hpAfter = VitalsModel.CurrentVitality(ap, content.CultivationModel, content.CultivationMethods);
        if (hpAfter != hpBefore)
        {
            int delta = hpAfter - hpBefore;
            lb.Row(delta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("气血", "Vitality"), $"{PreviewText.Signed(delta)} HP");
        }

        // 3. Mood
        if (ap.Mood != bp.Mood)
        {
            int delta = ap.Mood - bp.Mood;
            lb.Row(delta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("心境", "Mood"), $"{PreviewText.Signed(delta)} ({bp.Mood} → {ap.Mood})");
        }

        // 4. Days spent
        long dateDelta = after.CurrentDate.TotalDays - before.CurrentDate.TotalDays;
        int days = (int)Math.Max(result.SpendDays, dateDelta);
        if (days > 0)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("耗时", "Time"),
                PreviewText.L($"+{days} 日", days == 1 ? "+1 day" : $"+{days} days"));
        }

        // 5. Items gained / lost (aggregated by ItemId)
        var itemDeltas = ComputeItemDeltas(bp.Items, ap.Items);
        foreach (var (itemId, delta) in itemDeltas)
        {
            string name = PreviewText.ItemName(content, itemId);
            lb.Row(delta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                name, delta > 0 ? $"+×{delta}" : $"−×{-delta}");
        }

        // 6. Methods / Knowledge learned
        var beforeMethods = new HashSet<string>(bp.LearnedKnowledgeIds ?? Array.Empty<string>(), StringComparer.Ordinal);
        if (!string.IsNullOrEmpty(bp.CultivationMethodId)) beforeMethods.Add(bp.CultivationMethodId);
        if (!string.IsNullOrEmpty(bp.BodyMethodId)) beforeMethods.Add(bp.BodyMethodId);
        if (!string.IsNullOrEmpty(bp.SpiritMethodId)) beforeMethods.Add(bp.SpiritMethodId);

        var afterMethods = new List<string>(ap.LearnedKnowledgeIds ?? Array.Empty<string>());
        if (!string.IsNullOrEmpty(ap.CultivationMethodId)) afterMethods.Add(ap.CultivationMethodId);
        if (!string.IsNullOrEmpty(ap.BodyMethodId)) afterMethods.Add(ap.BodyMethodId);
        if (!string.IsNullOrEmpty(ap.SpiritMethodId)) afterMethods.Add(ap.SpiritMethodId);

        foreach (string methodId in afterMethods.Distinct(StringComparer.Ordinal))
        {
            if (beforeMethods.Add(methodId))
            {
                string title = PreviewText.T(
                    content.CombatMethods.FirstOrDefault(m => m.Id == methodId)?.DisplayName
                    ?? content.CultivationMethods.Methods.FirstOrDefault(m => m.Id == methodId)?.DisplayName
                    ?? content.KnowledgeCatalog.Find(methodId)?.DisplayName
                    ?? methodId);
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("习得功法/知识", "Learned"), title);
            }
        }

        // 7. Permanent modifiers
        var beforePerms = (bp.PermanentModifiers ?? new Dictionary<string, CharacterModifier>()).Keys.ToHashSet(StringComparer.Ordinal);
        if (ap.PermanentModifiers != null)
        {
            foreach (var kv in ap.PermanentModifiers)
            {
                if (beforePerms.Add(kv.Key))
                {
                    EffectDefinition? def = content.Effects.Find(kv.Key);
                    string name = def != null ? PreviewText.T(def.DisplayName) : kv.Key;
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("永久心得", "Permanent"), name);
                }
            }
        }

        // 8. Timed modifiers
        int timedBefore = bp.Modifiers.Count;
        if (ap.Modifiers.Count > timedBefore)
        {
            foreach (TimedModifier mod in ap.Modifiers.Skip(timedBefore))
            {
                EffectDefinition? def = !string.IsNullOrEmpty(mod.Source) ? content.Effects.Find(mod.Source) : null;
                string name = def != null ? PreviewText.T(def.DisplayName) : (!string.IsNullOrEmpty(mod.Source) ? mod.Source : mod.Effect.Stat);
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("限时状态", "Timed Status"), name);
            }
        }

        // 9. Acquired fortunes / traits
        var beforeAffixes = bp.Profile.FortuneTraitIds.ToHashSet(StringComparer.Ordinal);
        foreach (string id in ap.Profile.FortuneTraitIds)
        {
            if (beforeAffixes.Add(id))
            {
                AffixEntry? affix = content.Affixes.EntryById(id);
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("气运/词条", "Trait/Fortune"),
                    affix != null ? PreviewText.T(affix.Name) : id);
            }
        }

        // The game has already swapped in Rootless substitutes (QiyuFortuneChoice.insteadOf) here.
        if (ap.PendingFortuneChoice is { Ids.Count: > 0 } offer && !ReferenceEquals(offer, bp.PendingFortuneChoice))
        {
            string names = string.Join(PreviewText.L("、", ", "), offer.Ids.Select(id =>
                content.Affixes.EntryById(id) is { } entry ? PreviewText.T(entry.Name) : id));
            lb.Row(TooltipLedger.Tone.Gain,
                offer.Ids.Count > 1 ? PreviewText.L("气运择一", "Choose a Fortune") : PreviewText.L("可得气运", "Fortune Offered"), names);
        }

        // 10. Practice gains
        if (result.Practice != null)
        {
            foreach (var p in result.Practice)
            {
                if (p.Points > 0)
                {
                    string track = p.Track == "body" ? PreviewText.L("炼体进境", "Body Practice") : PreviewText.L("炼神进境", "Spirit Practice");
                    lb.Row(TooltipLedger.Tone.Gain, track, $"+{p.Points}");
                }
            }
        }

        // 11. Karma changes
        if (ap.KarmaLedger.Count > bp.KarmaLedger.Count)
        {
            foreach (var k in ap.KarmaLedger.Skip(bp.KarmaLedger.Count))
            {
                if (k.Amount != 0)
                {
                    lb.Row(k.Amount > 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                        PreviewText.L("业力", "Karma"),
                        $"{PreviewText.Signed(k.Amount)} ({PreviewText.T(k.Source)})");
                }
            }
        }

        // 12. Relationship / Favour / StoryFoe changes
        DescribeRelationDiff(before, after, lb);

        // 13. Battle
        if (result.Battle != null)
        {
            WorldCharacter? opp = after.PersonById(result.Battle.OpponentId) ?? before.PersonById(result.Battle.OpponentId);
            string oppName = opp != null ? PreviewText.NpcName(opp.Profile.Name) : PreviewText.L("对手", "Opponent");
            lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("触发战斗", "Combat"), oppName);
        }

        // 14. Loot container
        if (!string.IsNullOrEmpty(result.LootContainerId))
        {
            LootContainerState? bag = after.LootContainerList.FirstOrDefault(c => c.Id == result.LootContainerId);
            if (bag != null)
            {
                if (bag.Stones > 0)
                {
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("战利灵石", "Loot Stones"), $"+{bag.Stones}");
                }
                foreach (ItemStack s in bag.Items.Take(4))
                {
                    lb.Row(TooltipLedger.Tone.Gain, PreviewText.ItemName(content, s.ItemId), $"+×{s.Quantity}");
                }
            }
            else
            {
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("掉落拾取", "Loot"), PreviewText.L("开启战利品", "Opens loot container"));
            }
        }

        // 15. ContinuePromptId / StaysInTalk / Defer / Epilogue
        if (result.StaysInTalk)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("对话询问", "Ask"), PreviewText.L("留在此幕了解详情", "Stays in dialogue"));
        }
        int deferredBefore = before.MainlineState.PoPen?.Deferred?.Count ?? 0;
        int deferredAfter = after.MainlineState.PoPen?.Deferred?.Count ?? 0;
        if (deferredAfter > deferredBefore)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("暂缓处理", "Postpone"), PreviewText.L("稍后可继续", "Resume later"));
        }
        if (!string.IsNullOrEmpty(result.ContinuePromptId))
        {
            string? nextTitle = FindPromptTitle(after, content, result.ContinuePromptId);
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("剧情推进", "Continues"),
                string.IsNullOrEmpty(nextTitle)
                    ? PreviewText.L("进入下一幕对话", "Next dialogue scene")
                    : PreviewText.L($"进入下一幕 · {nextTitle}", $"Next scene · {nextTitle}"));
        }
        if (result.Epilogue)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("结局", "Epilogue"), PreviewText.L("进入结局结算", "Triggers epilogue"));
        }

        // 15b. Quest / Task guidance diff (covers all PoPen chains, Rootless, Ruins, Qiyus, Contracts, Escorts)
        DescribeTaskDiff(before, after, content, beforeTasks, lb);

        // 15c. Expanded world/character state diffs (contracts, escorts, favours, bonds, party, orgs, reputation, cultivation, lifespan, wounds)
        DescribeWorldAndPlayerDiff(before, after, content, lb);

        // 16. Hidden flags, marks, completed nodes, chained events, event vars
        if (showHidden)
        {
            DescribeHiddenDiff(before, after, content, lb);
        }

        if (lb.HasRows == false || OnlyHeader(lb))
        {
            bool storyMutated = !Equals(before.MainlineState, after.MainlineState)
                || after.ChainedEventList.Count != before.ChainedEventList.Count;
            if (storyMutated)
            {
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("剧情分支", "Story Branch"),
                    PreviewText.L("推进剧情或记录抉择", "Advances story or records choice"));
            }
            else
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后果", "Effect"), PreviewText.L("无数值变化", "No mechanical effect"));
            }
        }

        return lb.Build();
    }

    private static string? FindPromptTitle(WorldSnapshot world, IContentCatalog content, string promptId)
    {
        bool useRootless = RootlessMainlineService.Enabled(world, content)
            && !MainlineService.IsSharedScene(promptId);
        MainlinePrompt? p = useRootless
            ? RootlessMainlineService.FindPrompt(world, content, promptId)
            : MainlineService.FindPrompt(world, content, promptId);
        return p != null && !string.IsNullOrWhiteSpace(p.Title) ? PreviewText.T(p.Title) : null;
    }

    private static void DescribeTaskDiff(
        WorldSnapshot before,
        WorldSnapshot after,
        IContentCatalog content,
        TaskGuidanceView? beforeTasks,
        PreviewText.LedgerBuilder lb)
    {
        TaskGuidanceView bv = beforeTasks ?? TaskGuidanceService.Query(before, content);
        TaskGuidanceView av = TaskGuidanceService.Query(after, content);

        var bActive = bv.Tasks.Concat(bv.WaitingTasks).Concat(bv.RuinsTasks)
            .GroupBy(t => t.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var aActive = av.Tasks.Concat(av.WaitingTasks).Concat(av.RuinsTasks)
            .GroupBy(t => t.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var bDone = bv.CompletedTasks.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var kv in aActive)
        {
            GuidanceTask task = kv.Value;
            string title = PreviewText.T(task.Title);
            string obj = PreviewText.T(task.ShownObjective);
            if (!bActive.TryGetValue(kv.Key, out GuidanceTask? prev))
            {
                string val = string.IsNullOrWhiteSpace(obj) ? title : $"{title} ({obj})";
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("任务接取", "Quest Accepted"), val);
            }
            else if (!string.Equals(prev.ShownObjective, task.ShownObjective, StringComparison.Ordinal)
                || !string.Equals(prev.StepKey, task.StepKey, StringComparison.Ordinal))
            {
                string val = string.IsNullOrWhiteSpace(obj) ? title : $"{title} → {obj}";
                lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("任务推进", "Quest Updated"), val);
            }
        }

        foreach (CompletedGuidanceTask done in av.CompletedTasks)
        {
            if (bDone.Add(done.Id))
            {
                lb.Row(TooltipLedger.Tone.Gain, PreviewText.L("任务完成", "Quest Completed"), PreviewText.T(done.Title));
            }
        }

        var aDone = av.CompletedTasks.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var kv in bActive)
        {
            if (!aActive.ContainsKey(kv.Key) && !aDone.Contains(kv.Key))
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("任务结束", "Quest Closed"), PreviewText.T(kv.Value.Title));
            }
        }
    }

    private static void DescribeWorldAndPlayerDiff(
        WorldSnapshot before,
        WorldSnapshot after,
        IContentCatalog content,
        PreviewText.LedgerBuilder lb)
    {
        WorldCharacter bp = before.PlayerCharacter;
        WorldCharacter ap = after.PlayerCharacter;

        int cultDelta = ap.CultivationPoints - bp.CultivationPoints;
        if (cultDelta != 0)
        {
            lb.Row(cultDelta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("修为", "Cultivation"), PreviewText.Signed(cultDelta));
        }

        int lifeDelta = (ap.Longevity?.LongevityBonusYears ?? 0) - (bp.Longevity?.LongevityBonusYears ?? 0);
        if (lifeDelta != 0)
        {
            lb.Row(lifeDelta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                PreviewText.L("寿元", "Lifespan"), PreviewText.L($"{PreviewText.Signed(lifeDelta)} 年", $"{PreviewText.Signed(lifeDelta)} yr"));
        }

        if (ap.Wounds.Count != bp.Wounds.Count)
        {
            int delta = ap.Wounds.Count - bp.Wounds.Count;
            lb.Row(delta > 0 ? TooltipLedger.Tone.Loss : TooltipLedger.Tone.Gain,
                PreviewText.L("伤势", "Wounds"), PreviewText.Signed(delta));
        }

        int beforeFavours = before.Favours?.Count ?? 0;
        int afterFavours = after.Favours?.Count ?? 0;
        if (afterFavours != beforeFavours)
        {
            lb.Row(afterFavours > beforeFavours ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Plain,
                PreviewText.L("恩情", "Favours"), PreviewText.Signed(afterFavours - beforeFavours));
        }

        int beforeRelKinds = before.RelationKinds?.Count ?? 0;
        int afterRelKinds = after.RelationKinds?.Count ?? 0;
        if (afterRelKinds > beforeRelKinds)
        {
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("人物关系", "Relationship"),
                PreviewText.L($"新增 {afterRelKinds - beforeRelKinds} 项羁绊", $"+{afterRelKinds - beforeRelKinds} bond(s)"));
        }

        int beforeParty = before.Party?.MemberIds.Count ?? 0;
        int afterParty = after.Party?.MemberIds.Count ?? 0;
        if (afterParty != beforeParty)
        {
            int d = afterParty - beforeParty;
            lb.Row(d > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Plain,
                PreviewText.L("同行", "Party"), PreviewText.Signed(d));
        }

        if ((after.Contracts?.Count ?? 0) != (before.Contracts?.Count ?? 0))
        {
            int d = (after.Contracts?.Count ?? 0) - (before.Contracts?.Count ?? 0);
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("委托", "Contracts"), PreviewText.Signed(d));
        }

        if ((after.EscortRuns?.Count ?? 0) != (before.EscortRuns?.Count ?? 0))
        {
            int d = (after.EscortRuns?.Count ?? 0) - (before.EscortRuns?.Count ?? 0);
            lb.Row(TooltipLedger.Tone.Plain, PreviewText.L("护送", "Escort"), PreviewText.Signed(d));
        }

        int repBefore = before.ReputationList.Count;
        int repAfter = after.ReputationList.Count;
        if (repAfter != repBefore)
        {
            lb.Row(TooltipLedger.Tone.Plain,
                PreviewText.L("声望记录", "Reputation"), PreviewText.Signed(repAfter - repBefore));
        }
    }

    private static bool OnlyHeader(PreviewText.LedgerBuilder lb)
    {
        string built = lb.Build();
        return !built.Contains('\n', StringComparison.Ordinal);
    }

    private static Dictionary<string, int> ComputeItemDeltas(IReadOnlyList<ItemStack> before, IReadOnlyList<ItemStack> after)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (ItemStack s in after)
        {
            counts[s.ItemId] = counts.GetValueOrDefault(s.ItemId) + s.Quantity;
        }
        foreach (ItemStack s in before)
        {
            counts[s.ItemId] = counts.GetValueOrDefault(s.ItemId) - s.Quantity;
        }
        return counts.Where(kv => kv.Value != 0)
            .OrderByDescending(kv => kv.Value)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    private static void DescribeRelationDiff(WorldSnapshot before, WorldSnapshot after, PreviewText.LedgerBuilder lb)
    {
        var beforeAff = before.Relations
            .Where(r => r.State.ToId == before.PlayerPersonId || r.State.FromId == before.PlayerPersonId)
            .GroupBy(r => (r.State.FromId, r.State.ToId))
            .ToDictionary(g => g.Key, g => g.First().State.AffinityValue);

        foreach (WorldRelation r in after.Relations)
        {
            if (r.State.ToId != after.PlayerPersonId && r.State.FromId != after.PlayerPersonId) continue;
            var key = (r.State.FromId, r.State.ToId);
            int prev = beforeAff.GetValueOrDefault(key, 0);
            int delta = r.State.AffinityValue - prev;
            if (delta != 0)
            {
                string otherId = r.State.FromId == after.PlayerPersonId ? r.State.ToId : r.State.FromId;
                string npc = PreviewText.NpcName(after.PersonById(otherId)?.Profile.Name ?? otherId);
                lb.Row(delta > 0 ? TooltipLedger.Tone.Gain : TooltipLedger.Tone.Loss,
                    PreviewText.L($"好感 · {npc}", $"Affinity · {npc}"), PreviewText.Signed(delta));
            }
        }

        var beforeFoes = before.MainlineState.StoryFoes.ToHashSet(StringComparer.Ordinal);
        foreach (string foeId in after.MainlineState.StoryFoes)
        {
            if (beforeFoes.Add(foeId))
            {
                string npc = PreviewText.NpcName(after.PersonById(foeId)?.Profile.Name ?? foeId);
                lb.Row(TooltipLedger.Tone.Loss, PreviewText.L("剧情敌对", "Story Foe"), npc);
            }
        }
    }

    private static void DescribeHiddenDiff(
        WorldSnapshot before,
        WorldSnapshot after,
        IContentCatalog content,
        PreviewText.LedgerBuilder lb)
    {
        var bm = before.MainlineState;
        var am = after.MainlineState;

        var oldFlags = bm.Flags.ToHashSet(StringComparer.Ordinal);
        foreach (string flag in am.Flags)
        {
            if (oldFlags.Add(flag))
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("隐藏标记", "Hidden Flag"), flag);
            }
        }

        foreach (var kv in am.MarkList)
        {
            if (!bm.MarkList.TryGetValue(kv.Key, out int oldVal) || oldVal != kv.Value)
            {
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("进度印记", "Story Mark"), $"{kv.Key} = {kv.Value}");
            }
        }

        int oldChains = before.ChainedEventList.Count;
        if (after.ChainedEventList.Count > oldChains)
        {
            foreach (ChainedEvent ch in after.ChainedEventList.Skip(oldChains))
            {
                EventTemplateDefinition? tpl = content.Events.ForKind(ch.Kind);
                string title = tpl != null ? PreviewText.T(tpl.Title) : ch.Kind;
                lb.Row(TooltipLedger.Tone.Muted, PreviewText.L("后续事件", "Follow-up"), title);
            }
        }
    }
}
