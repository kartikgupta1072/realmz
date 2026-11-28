using System;
using System.Collections.Generic;
using RealmzCore.Data;
using RealmzCore.Rules;

namespace RealmzCore.Combat
{
    public static class MonsterAi
    {
        private sealed class AiDecision
        {
            public AiDecision(
                CombatIntentActionType actionKind,
                string actionType,
                GridCoord targetCoord,
                string targetId,
                GridCoord? moveCoord = null,
                string spellKey = "",
                IReadOnlyList<GridCoord>? telegraphedTiles = null)
            {
                ActionKind = actionKind;
                ActionType = actionType;
                TargetCoord = targetCoord;
                TargetId = targetId;
                MoveCoord = moveCoord;
                SpellKey = spellKey;
                TelegraphedTiles = telegraphedTiles ?? Array.Empty<GridCoord>();
            }

            public CombatIntentActionType ActionKind { get; }
            public string ActionType { get; }
            public GridCoord TargetCoord { get; }
            public string TargetId { get; }
            public GridCoord? MoveCoord { get; }
            public string SpellKey { get; }
            public IReadOnlyList<GridCoord> TelegraphedTiles { get; }
        }

        public static EnemyIntentPrediction PredictNextIntent(TacticalCombatSession session, string? actorId = null)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            CombatantState? actor = string.IsNullOrWhiteSpace(actorId)
                ? session.CurrentActor
                : session.GetCombatant(actorId!);

            if (actor == null || !actor.IsAlive || session.Outcome != CombatOutcome.InProgress)
            {
                return new EnemyIntentPrediction(
                    actor?.Id ?? string.Empty,
                    actor?.Position ?? new GridCoord(0, 0),
                    "Hold",
                    CombatIntentActionType.Hold,
                    string.Empty,
                    actor?.Position ?? new GridCoord(0, 0),
                    hasPlannedMove: false);
            }

            if (actor.HasActiveTelegraph)
            {
                CombatantState? telTarget = !string.IsNullOrWhiteSpace(actor.TelegraphedTargetId)
                    ? session.GetCombatant(actor.TelegraphedTargetId)
                    : null;
                if (telTarget == null || !telTarget.IsAlive)
                {
                    List<CombatantState> foes = CollectLivingBySide(
                        session,
                        actor.Side == CombatSide.Monster ? CombatSide.Hero : CombatSide.Monster);
                    telTarget = FindNearestEnemy(actor.Position, foes);
                }

                return new EnemyIntentPrediction(
                    actorId: actor.Id,
                    targetCoord: telTarget?.Position ?? actor.Position,
                    actionType: actor.TelegraphedSkillName,
                    actionKind: CombatIntentActionType.MeleeAttack,
                    targetId: telTarget?.Id ?? string.Empty,
                    plannedMoveCoord: actor.Position,
                    hasPlannedMove: false,
                    telegraphedTiles: telTarget != null ? new[] { telTarget.Position } : Array.Empty<GridCoord>());
            }

            AiDecision decision = ChooseNextDecision(session, actor, dryRun: true);
            return new EnemyIntentPrediction(
                actorId: actor.Id,
                targetCoord: decision.TargetCoord,
                actionType: decision.ActionType,
                actionKind: decision.ActionKind,
                targetId: decision.TargetId,
                plannedMoveCoord: decision.MoveCoord ?? actor.Position,
                hasPlannedMove: decision.MoveCoord.HasValue && decision.MoveCoord.Value != actor.Position,
                spellKey: decision.SpellKey,
                telegraphedTiles: decision.TelegraphedTiles);
        }

        public static CombatActionResult ExecuteTurn(TacticalCombatSession session)
        {
            if (session == null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (session.Outcome != CombatOutcome.InProgress)
            {
                return new CombatActionResult(false, "Combat has ended.");
            }

            CombatantState? actor = session.CurrentActor;
            if (actor == null)
            {
                return new CombatActionResult(false, "No current actor.");
            }

            if (!actor.IsConscious)
            {
                if (actor.HasActiveTelegraph)
                {
                    actor.ClearTelegraph();
                }

                session.AppendLog(actor.Id, actor.Name, "Skip", $"{actor.Name} is incapacitated and cannot act.");
                session.EndTurn();
                return new CombatActionResult(true, $"{actor.Name} is incapacitated.");
            }

            List<CombatantState> enemies = CollectLivingBySide(
                session,
                actor.Side == CombatSide.Monster ? CombatSide.Hero : CombatSide.Monster);
            if (enemies.Count == 0)
            {
                session.EndTurn();
                return new CombatActionResult(true, $"{actor.Name} has no targets.");
            }

            if (actor.HasActiveTelegraph)
            {
                if (actor.IsBroken || actor.Conditions.Has(CharConditionId.Confused) || actor.Conditions.Has(CharConditionId.RunsAway))
                {
                    string interruptedName = actor.TelegraphedSkillName;
                    actor.ClearTelegraph();
                    session.AppendLog(actor.Id, actor.Name, "TelegraphCancelled", $"{actor.Name}'s {interruptedName} was interrupted!");
                }
                else
                {
                    CombatActionResult telRes = ExecuteTelegraphedMove(session, actor, enemies);
                    if (session.Outcome == CombatOutcome.InProgress &&
                        string.Equals(session.CurrentActorId, actor.Id, StringComparison.Ordinal))
                    {
                        session.EndTurn();
                    }
                    return telRes;
                }
            }

            if (WeaknessAndBreakHelper.IsTelegraphEligible(actor) &&
                session.RoundNumber >= 2 &&
                !actor.IsBroken &&
                !actor.Conditions.Has(CharConditionId.Confused) &&
                !actor.Conditions.Has(CharConditionId.RunsAway) &&
                ShouldTriggerTelegraphThisTurn(session.RoundNumber, session.TurnNumber, actor.Id))
            {
                CombatantState? telTarget = FindNearestEnemy(actor.Position, enemies);
                if (telTarget != null)
                {
                    string skillName = WeaknessAndBreakHelper.ChooseTelegraphSkillName(actor);
                    actor.SetTelegraph(skillName, telTarget.Id);
                    string telMsg = $"{actor.Name} begins charging {skillName} aimed at {telTarget.Name}!";
                    session.AppendLog(actor.Id, actor.Name, "Telegraph", telMsg, new[] { telTarget.Id });
                    if (session.Outcome == CombatOutcome.InProgress &&
                        string.Equals(session.CurrentActorId, actor.Id, StringComparison.Ordinal))
                    {
                        session.EndTurn();
                    }
                    return new CombatActionResult(true, telMsg);
                }
            }

            CombatActionResult finalResult = new CombatActionResult(true, $"{actor.Name} holds position.");
            bool tookAttackOrCast = false;
            bool tookTonguePull = false;
            const int maxSubActions = 5;

            for (int step = 0; step < maxSubActions; step++)
            {
                if (session.Outcome != CombatOutcome.InProgress ||
                    !string.Equals(session.CurrentActorId, actor.Id, StringComparison.Ordinal) ||
                    !actor.IsConscious ||
                    (actor.Economy.UsesApForActions
                        ? (actor.Economy.CurrentAp < CombatActionEconomy.DefaultGuardApCost && actor.Economy.MoveRemaining <= 0)
                        : (!actor.Economy.HasSlot(CombatActionSlot.MainAction) &&
                           !actor.Economy.HasSlot(CombatActionSlot.BonusAction) &&
                           actor.Economy.MoveRemaining <= 0)) ||
                    actor.IsGuarding)
                {
                    break;
                }

                enemies = CollectLivingBySide(
                    session,
                    actor.Side == CombatSide.Monster ? CombatSide.Hero : CombatSide.Monster);
                if (enemies.Count == 0)
                {
                    break;
                }

                int apBefore = actor.Economy.CurrentAp;
                int freeBefore = actor.Economy.FreeMoveTilesRemaining;
                int moveBefore = actor.Economy.MoveRemaining;
                bool mainBefore = actor.Economy.HasSlot(CombatActionSlot.MainAction);
                bool bonusBefore = actor.Economy.HasSlot(CombatActionSlot.BonusAction);

                // If already attacked/cast this turn and only <= 2 AP (or no Main/Bonus action left), finish cleanly.
                if (tookAttackOrCast)
                {
                    if (actor.Economy.IsDnd5eMode)
                    {
                        bool canFollowUpPull = !tookTonguePull &&
                                               actor.Economy.HasSlot(CombatActionSlot.BonusAction) &&
                                               actor.HasSpecialAbility("tongue_pull") &&
                                               TryPickBestTonguePull(session, actor, enemies, ignoreBudget: false, out _, out _);
                        if (!actor.Economy.HasSlot(CombatActionSlot.MainAction) && !canFollowUpPull)
                        {
                            break;
                        }
                    }
                    else
                    {
                        bool canFollowUpCast = TryFindBestSpell(session, actor, actor.Position, ignoreActionBudget: false, out _, out _, out _, out _, out _);
                        bool canFollowUpRanged = actor.RangedRange > 1 && !string.IsNullOrWhiteSpace(actor.RangedDice) &&
                                                 PickBestRangedTarget(session, actor, actor.Position, enemies, ignoreActionBudget: false, out _) != null;
                        bool canFollowUpMelee = PickBestMeleeTarget(session, actor, actor.Position, enemies, ignoreActionBudget: false, out _) != null;
                        bool canFollowUpPull = !tookTonguePull && actor.HasSpecialAbility("tongue_pull") &&
                                               TryPickBestTonguePull(session, actor, enemies, ignoreBudget: false, out _, out _);
                        if (!canFollowUpCast && !canFollowUpRanged && !canFollowUpMelee && !canFollowUpPull)
                        {
                            break;
                        }
                    }
                }

                AiDecision decision = ChooseNextDecision(session, actor, dryRun: false, allowTonguePull: !tookTonguePull);

                if (decision.ActionKind == CombatIntentActionType.Flee)
                {
                    if (decision.MoveCoord.HasValue && decision.MoveCoord.Value != actor.Position)
                    {
                        finalResult = session.TryMoveTo(decision.MoveCoord.Value);
                    }
                    break;
                }

                // If already acted and holding with <= 2 AP out of immediate strike/cast range, bank AP for next turn.
                if (tookAttackOrCast &&
                    decision.ActionKind == CombatIntentActionType.Hold &&
                    actor.Economy.CurrentAp <= CombatActionEconomy.DefaultMaxCarryoverAp)
                {
                    break;
                }

                bool moved = false;
                if (decision.MoveCoord.HasValue && decision.MoveCoord.Value != actor.Position)
                {
                    CombatActionResult moveRes = session.TryMoveTo(decision.MoveCoord.Value);
                    moved = moveRes.Success;
                    if (moved)
                    {
                        finalResult = moveRes;
                    }

                    if (session.Outcome != CombatOutcome.InProgress || !actor.IsConscious)
                    {
                        break;
                    }
                }

                CombatActionResult? actionResult = null;
                if (string.Equals(decision.ActionType, "TonguePull", StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(decision.TargetId))
                {
                    CombatActionResult pullRes = session.ExecuteTonguePull(decision.TargetId);
                    if (pullRes.Success)
                    {
                        actionResult = pullRes;
                        tookTonguePull = true;
                    }
                }

                if (actionResult == null &&
                    string.Equals(decision.ActionType, "Cleave", StringComparison.Ordinal) &&
                    !string.IsNullOrEmpty(decision.TargetId) &&
                    session.PreviewMeleeAttack(actor.Id, decision.TargetId).CanExecute)
                {
                    actionResult = session.ExecuteCleaveAttack(decision.TargetId);
                }

                if (actionResult == null &&
                    (decision.ActionKind == CombatIntentActionType.CastSpell ||
                     decision.ActionKind == CombatIntentActionType.MoveAndCast ||
                     decision.ActionKind == CombatIntentActionType.HealAlly) &&
                    !string.IsNullOrEmpty(decision.SpellKey))
                {
                    TacticalSpellPreview postMoveSpell = session.PreviewSpell(actor.Id, decision.SpellKey, decision.TargetCoord);
                    if (postMoveSpell.CanExecute)
                    {
                        actionResult = session.CastSpell(decision.SpellKey, decision.TargetCoord);
                    }
                }

                if (actionResult == null &&
                    TryFindBestSpell(session, actor, actor.Position, ignoreActionBudget: false, out string? fallbackSpellKey, out GridCoord fallbackSpellCenter, out _, out _, out _) &&
                    fallbackSpellKey != null)
                {
                    actionResult = session.CastSpell(fallbackSpellKey, fallbackSpellCenter);
                }

                if (actionResult == null &&
                    (decision.ActionKind == CombatIntentActionType.RangedAttack ||
                     decision.ActionKind == CombatIntentActionType.MoveAndRanged) &&
                    !string.IsNullOrEmpty(decision.TargetId) &&
                    session.PreviewRangedAttack(actor.Id, decision.TargetId).CanExecute)
                {
                    actionResult = session.ExecuteRangedAttack(decision.TargetId);
                }

                if (actionResult == null &&
                    actor.RangedRange > 1 &&
                    !string.IsNullOrWhiteSpace(actor.RangedDice))
                {
                    CombatantState? bestRanged = PickBestRangedTarget(session, actor, actor.Position, enemies, ignoreActionBudget: false, out _);
                    if (bestRanged != null)
                    {
                        actionResult = session.ExecuteRangedAttack(bestRanged.Id);
                    }
                }

                if (actionResult == null)
                {
                    CombatantState? meleeTarget = !string.IsNullOrEmpty(decision.TargetId) &&
                                                  decision.ActionKind == CombatIntentActionType.MeleeAttack
                        ? session.GetCombatant(decision.TargetId)
                        : null;
                    if (meleeTarget == null || !session.PreviewMeleeAttack(actor.Id, meleeTarget.Id).CanExecute)
                    {
                        meleeTarget = PickBestMeleeTarget(session, actor, actor.Position, enemies, ignoreActionBudget: false, out _);
                    }

                    if (meleeTarget != null)
                    {
                        if (actor.HasSpecialAbility("cleave_2tile") &&
                            session.FindBestCleaveSecondaryTarget(actor, meleeTarget) != null)
                        {
                            actionResult = session.ExecuteCleaveAttack(meleeTarget.Id);
                        }
                        else
                        {
                            actionResult = session.ExecuteMeleeAttack(meleeTarget.Id);
                        }
                    }
                }

                if (actionResult != null && actionResult.Success)
                {
                    finalResult = actionResult;
                    tookAttackOrCast = true;
                    continue;
                }

                // In D&D 5e / Split MP-AP, if a melee monster could not reach an enemy after its normal Move, Dash once to close the gap.
                if ((actor.Economy.IsDnd5eMode || actor.Economy.IsSplitMpApMode) &&
                    !tookAttackOrCast &&
                    !actor.PrefersRanged &&
                    actor.Economy.CanPerformDash &&
                    MinChebyshevDistance(actor.Position, enemies) > 1)
                {
                    CombatActionResult dashRes = session.ExecuteDash();
                    if (dashRes.Success)
                    {
                        finalResult = dashRes;
                        continue;
                    }
                }

                if (!tookAttackOrCast && actor.Economy.HasSlot(actor.Economy.GuardSlot))
                {
                    finalResult = session.GuardOverwatch();
                    break;
                }

                if (moved && (actor.Economy.CurrentAp != apBefore || actor.Economy.MoveRemaining != moveBefore))
                {
                    continue;
                }

                if (actor.Economy.CurrentAp == apBefore &&
                    actor.Economy.FreeMoveTilesRemaining == freeBefore &&
                    actor.Economy.MoveRemaining == moveBefore &&
                    actor.Economy.HasSlot(CombatActionSlot.MainAction) == mainBefore &&
                    actor.Economy.HasSlot(CombatActionSlot.BonusAction) == bonusBefore)
                {
                    break;
                }
            }

            if (session.Outcome == CombatOutcome.InProgress &&
                string.Equals(session.CurrentActorId, actor.Id, StringComparison.Ordinal))
            {
                session.EndTurn();
            }

            return finalResult;
        }

        private static AiDecision ChooseNextDecision(
            TacticalCombatSession session,
            CombatantState actor,
            bool dryRun,
            bool allowTonguePull = true)
        {
            if (!actor.IsConscious)
            {
                return new AiDecision(CombatIntentActionType.Hold, "Hold", actor.Position, string.Empty);
            }

            List<CombatantState> allies = CollectLivingBySide(session, actor.Side);
            List<CombatantState> enemies = CollectLivingBySide(
                session,
                actor.Side == CombatSide.Monster ? CombatSide.Hero : CombatSide.Monster);

            if (enemies.Count == 0)
            {
                return new AiDecision(CombatIntentActionType.Hold, "Hold", actor.Position, string.Empty);
            }

            bool ignoreBudget = dryRun;
            IReadOnlyList<ReachableTileInfo> reachable = session.GetReachableTilesInternal(actor.Id, ignoreMoveRemaining: dryRun);

            // 1. Panicked units flee away from enemies.
            if (actor.Conditions.Has(CharConditionId.RunsAway))
            {
                GridCoord? fleeCoord = PickBestFleeCoord(reachable, enemies);
                return new AiDecision(
                    CombatIntentActionType.Flee,
                    "Flee",
                    fleeCoord ?? actor.Position,
                    string.Empty,
                    fleeCoord);
            }

            // 2. Check if already adjacent to any living enemy.
            CombatantState? adjacentMelee = PickBestMeleeTarget(session, actor, actor.Position, enemies, ignoreBudget, out int meleeScore);
            bool isAdjacentToEnemy = adjacentMelee != null;

            // 3. Check spellcasting from current position (including ground centroid AoEs).
            if (TryFindBestSpell(
                    session,
                    actor,
                    actor.Position,
                    ignoreBudget,
                    out string? spellKeyHere,
                    out GridCoord spellCenterHere,
                    out string spellTargetHere,
                    out bool isHealHere,
                    out int spellScoreHere) &&
                spellKeyHere != null)
            {
                // If ranged-preferring caster is adjacent and can kite safely first, check kiting below!
                if (!actor.PrefersRanged || !isAdjacentToEnemy || isHealHere)
                {
                    return new AiDecision(
                        isHealHere ? CombatIntentActionType.HealAlly : CombatIntentActionType.CastSpell,
                        isHealHere ? "HealAlly" : "CastSpell",
                        spellCenterHere,
                        spellTargetHere,
                        moveCoord: null,
                        spellKey: spellKeyHere);
                }

                // If adjacent caster cannot find a better kite retreat, cast right here.
                if (!TryFindBestKiteDecision(session, actor, reachable, enemies, ignoreBudget, out AiDecision? kiteCasterDecision))
                {
                    return new AiDecision(
                        CombatIntentActionType.CastSpell,
                        "CastSpell",
                        spellCenterHere,
                        spellTargetHere,
                        moveCoord: null,
                        spellKey: spellKeyHere);
                }

                // Compare casting immediately vs kiting + casting/shooting.
                if (spellScoreHere >= 150)
                {
                    return new AiDecision(
                        CombatIntentActionType.CastSpell,
                        "CastSpell",
                        spellCenterHere,
                        spellTargetHere,
                        moveCoord: null,
                        spellKey: spellKeyHere);
                }

                return kiteCasterDecision!;
            }

            // 4. Ranged/caster kiting when pinned adjacent to an enemy.
            if (actor.PrefersRanged && isAdjacentToEnemy)
            {
                if (TryFindBestKiteDecision(session, actor, reachable, enemies, ignoreBudget, out AiDecision? kiteDecision))
                {
                    return kiteDecision!;
                }
            }

            // 4b. Orc Cleave when 2+ living enemies are adjacent (or reachable adjacent for melee units).
            if (actor.HasSpecialAbility("cleave_2tile") && !actor.PrefersRanged)
            {
                if (TryPickBestCleaveAt(session, actor, actor.Position, enemies, ignoreBudget, out CombatantState? cleavePrimary, out CombatantState? cleaveSecondary) &&
                    cleavePrimary != null &&
                    cleaveSecondary != null)
                {
                    return new AiDecision(
                        CombatIntentActionType.MeleeAttack,
                        "Cleave",
                        cleavePrimary.Position,
                        cleavePrimary.Id,
                        moveCoord: null,
                        telegraphedTiles: new[] { cleavePrimary.Position, cleaveSecondary.Position });
                }
            }

            // 5. Standing melee attack if already engaged (and not a kiting ranged unit that retreated).
            if (adjacentMelee != null && !actor.PrefersRanged)
            {
                return new AiDecision(
                    CombatIntentActionType.MeleeAttack,
                    "MeleeAttack",
                    adjacentMelee.Position,
                    adjacentMelee.Id);
            }

            // 5b. Giant Frog TonguePull (range 2..4, non-blocked LOS, prefers pulling onto hazards or off high ground).
            if (allowTonguePull &&
                actor.HasSpecialAbility("tongue_pull") &&
                TryPickBestTonguePull(session, actor, enemies, ignoreBudget, out CombatantState? pullTarget, out GridCoord pullDest) &&
                pullTarget != null)
            {
                return new AiDecision(
                    CombatIntentActionType.RangedAttack,
                    "TonguePull",
                    pullTarget.Position,
                    pullTarget.Id,
                    moveCoord: null,
                    telegraphedTiles: new[] { pullTarget.Position, pullDest });
            }

            // 6. Standing ranged shot if in range & clear/partial LOS (unless high_ground_seeker can climb to a higher bluff and still shoot).
            if (actor.RangedRange > 1 && !string.IsNullOrWhiteSpace(actor.RangedDice))
            {
                CombatantState? rangedHere = PickBestRangedTarget(session, actor, actor.Position, enemies, ignoreBudget, out _);
                if (rangedHere != null && !isAdjacentToEnemy)
                {
                    if (actor.HasSpecialAbility("high_ground_seeker") &&
                        TryFindBestMoveAndRanged(session, actor, reachable, enemies, out AiDecision? climbDecision, requireHigherElevationThan: session.Grid.GetElevation(actor.Position.X, actor.Position.Y), requireApForShot: !ignoreBudget) &&
                        climbDecision != null)
                    {
                        return climbDecision;
                    }

                    return new AiDecision(
                        CombatIntentActionType.RangedAttack,
                        "RangedAttack",
                        rangedHere.Position,
                        rangedHere.Id);
                }
            }

            // 7. Move-then-cast for casters starting out of range/LOS.
            if (actor.SpellIds.Count > 0 && actor.Sp > 0 && !actor.Conditions.Has(CharConditionId.Silenced))
            {
                if (TryFindBestMoveAndCast(session, actor, reachable, out AiDecision? moveCast))
                {
                    return moveCast!;
                }
            }

            // 8. Move-then-shoot for ranged units out of range or blocked by wall.
            if (actor.RangedRange > 1 && !string.IsNullOrWhiteSpace(actor.RangedDice))
            {
                if (TryFindBestMoveAndRanged(session, actor, reachable, enemies, out AiDecision? moveRanged))
                {
                    return moveRanged!;
                }
            }

            // 9. If adjacent melee fallback exists (e.g. archer pinned with no kite exit), swing!
            if (adjacentMelee != null)
            {
                return new AiDecision(
                    CombatIntentActionType.MeleeAttack,
                    "MeleeAttack",
                    adjacentMelee.Position,
                    adjacentMelee.Id);
            }

            // 9b. Move-then-Cleave if reachable tile puts 2+ enemies in cleave reach.
            if (actor.HasSpecialAbility("cleave_2tile") && !actor.PrefersRanged)
            {
                if (TryPickBestMoveAndCleave(session, actor, reachable, enemies, ignoreBudget, out AiDecision? moveCleave) &&
                    moveCleave != null)
                {
                    return moveCleave;
                }
            }

            // 10. Move toward best melee engagement tile (preferring flanking, High Ground, no AoO, safe surface).
            if (TryPickBestApproachTile(session, actor, reachable, enemies, out ReachableTileInfo? attackTile, out CombatantState? attackTarget, out ReachableTileInfo? approachTile))
            {
                if (attackTile != null && attackTarget != null)
                {
                    return new AiDecision(
                        CombatIntentActionType.MoveAndAttack,
                        "MoveAndAttack",
                        attackTarget.Position,
                        attackTarget.Id,
                        attackTile.Coord);
                }

                if (approachTile != null)
                {
                    CombatantState? nearest = FindNearestEnemy(approachTile.Coord, enemies);
                    return new AiDecision(
                        CombatIntentActionType.Guard,
                        "MoveAndGuard",
                        nearest?.Position ?? approachTile.Coord,
                        nearest?.Id ?? string.Empty,
                        approachTile.Coord);
                }
            }

            return new AiDecision(CombatIntentActionType.Guard, "Guard", actor.Position, string.Empty);
        }

        private static bool TryFindBestSpell(
            TacticalCombatSession session,
            CombatantState actor,
            GridCoord fromPos,
            bool ignoreActionBudget,
            out string? bestSpellKey,
            out GridCoord bestCenter,
            out string bestTargetId,
            out bool isHeal,
            out int bestScore)
        {
            bestSpellKey = null;
            bestCenter = fromPos;
            bestTargetId = string.Empty;
            isHeal = false;
            bestScore = int.MinValue;

            if (actor.SpellIds.Count == 0 || actor.Sp <= 0 || actor.Conditions.Has(CharConditionId.Silenced))
            {
                return false;
            }

            List<CombatantState> allies = CollectLivingBySide(session, actor.Side);
            List<CombatantState> enemies = CollectLivingBySide(
                session,
                actor.Side == CombatSide.Monster ? CombatSide.Hero : CombatSide.Monster);

            HashSet<GridCoord> candidateCenters = BuildCandidateSpellCenters(session.Grid, enemies);

            for (int i = 0; i < actor.SpellIds.Count; i++)
            {
                int spellId = actor.SpellIds[i];
                if (!session.Spells.TryGetValue(spellId, out SpellDefinition? spell) || actor.Sp < spell.SpCost)
                {
                    continue;
                }

                string spellKey = !string.IsNullOrWhiteSpace(spell.Key) ? spell.Key : spell.Id.ToString();
                if (string.Equals(spell.EffectKind, "Heal", StringComparison.OrdinalIgnoreCase))
                {
                    CombatantState? injured = null;
                    for (int a = 0; a < allies.Count; a++)
                    {
                        CombatantState ally = allies[a];
                        if (ally.Hp * 100 <= ally.MaxHp * 65 && (injured == null || ally.Hp < injured.Hp))
                        {
                            injured = ally;
                        }
                    }

                    if (injured != null)
                    {
                        TacticalSpellPreview preview = session.PreviewSpellInternal(
                            actor.Id,
                            spellKey,
                            injured.Position,
                            fromPos,
                            ignoreActionBudget);
                        if (preview.CanExecute)
                        {
                            int score = 120 + (100 - ((injured.Hp * 100) / Math.Max(1, injured.MaxHp)));
                            if (score > bestScore)
                            {
                                bestScore = score;
                                bestSpellKey = spellKey;
                                bestCenter = injured.Position;
                                bestTargetId = injured.Id;
                                isHeal = true;
                            }
                        }
                    }
                }
                else if (!string.Equals(spell.EffectKind, "Buff", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(spell.EffectKind, "Cure", StringComparison.OrdinalIgnoreCase))
                {
                    foreach (GridCoord center in candidateCenters)
                    {
                        TacticalSpellPreview preview = session.PreviewSpellInternal(
                            actor.Id,
                            spellKey,
                            center,
                            fromPos,
                            ignoreActionBudget);
                        if (!preview.CanExecute || preview.AoeFootprint.AffectedAllyIds.Count > 0)
                        {
                            continue;
                        }

                        int nonImmuneHits = 0;
                        int lowHpBonus = 0;
                        string primaryTargetId = string.Empty;
                        int lowestHp = int.MaxValue;

                        for (int e = 0; e < preview.AoeFootprint.AffectedEnemyIds.Count; e++)
                        {
                            CombatantState? victim = session.GetCombatant(preview.AoeFootprint.AffectedEnemyIds[e]);
                            if (victim == null || !victim.IsAlive || TacticalCombatSession.IsTargetImmuneToSpell(victim, spell))
                            {
                                continue;
                            }

                            nonImmuneHits++;
                            lowHpBonus += Math.Max(0, 30 - victim.Hp);
                            if (victim.Hp < lowestHp)
                            {
                                lowestHp = victim.Hp;
                                primaryTargetId = victim.Id;
                            }
                        }

                        if (nonImmuneHits == 0)
                        {
                            continue;
                        }

                        int comboBonus = ScoreSpellSurfaceCombo(session.Grid, preview.AoeFootprint.AffectedTiles, spell.DamageType);
                        bool directOnUnit = session.GetLivingUnitAt(center) != null;
                        int score = (nonImmuneHits * 100) + lowHpBonus + comboBonus + (directOnUnit ? 5 : 0);

                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestSpellKey = spellKey;
                            bestCenter = center;
                            bestTargetId = primaryTargetId;
                            isHeal = false;
                        }
                    }
                }
            }

            return bestSpellKey != null;
        }

        private static bool TryFindBestKiteDecision(
            TacticalCombatSession session,
            CombatantState actor,
            IReadOnlyList<ReachableTileInfo> reachable,
            List<CombatantState> enemies,
            bool ignoreBudget,
            out AiDecision? bestKite)
        {
            bestKite = null;
            int bestScore = int.MinValue;

            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                int minDist = MinChebyshevDistance(tile.Coord, enemies);
                if (minDist < 2)
                {
                    continue;
                }

                int surfacePenalty = GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                int elevMult = actor.HasSpecialAbility("high_ground_seeker") ? 35 : 15;
                int elevBonus = session.Grid.GetElevation(tile.Coord.X, tile.Coord.Y) * elevMult;
                int aooPenalty = tile.ProvokesAoO ? -25 : 20;

                if (actor.SpellIds.Count > 0 && actor.Sp > 0 && !actor.Conditions.Has(CharConditionId.Silenced))
                {
                    if (TryFindBestSpell(
                            session,
                            actor,
                            tile.Coord,
                            ignoreActionBudget: true,
                            out string? spellKey,
                            out GridCoord spellCenter,
                            out string targetId,
                            out bool isHeal,
                            out int spellScore) &&
                        !isHeal &&
                        spellKey != null)
                    {
                        if (!ignoreBudget)
                        {
                            TacticalSpellPreview spCheck = session.PreviewSpellInternal(actor.Id, spellKey, spellCenter, tile.Coord, ignoreActionBudget: true);
                            if (actor.Economy.IsUnifiedApMode
                                ? (tile.PathCost + spCheck.ApCost > actor.Economy.CurrentAp)
                                : (tile.PathCost > actor.Economy.MoveRemaining || !actor.Economy.HasApFor(spCheck.ApCost)))
                            {
                                continue;
                            }
                        }
                        int totalScore = spellScore + elevBonus + aooPenalty - surfacePenalty - tile.PathCost;
                        if (totalScore > bestScore)
                        {
                            bestScore = totalScore;
                            bestKite = new AiDecision(
                                CombatIntentActionType.MoveAndCast,
                                "MoveAndCast",
                                spellCenter,
                                targetId,
                                tile.Coord,
                                spellKey);
                        }
                    }
                }

                if (actor.RangedRange > 1 && !string.IsNullOrWhiteSpace(actor.RangedDice))
                {
                    CombatantState? rangedTarget = PickBestRangedTarget(
                        session,
                        actor,
                        tile.Coord,
                        enemies,
                        ignoreActionBudget: true,
                        out int rangedScore);
                    if (rangedTarget != null &&
                        (ignoreBudget || (actor.Economy.IsUnifiedApMode
                            ? tile.PathCost + actor.RangedApCost <= actor.Economy.CurrentAp
                            : (tile.PathCost <= actor.Economy.MoveRemaining && actor.Economy.HasApFor(actor.RangedApCost)))))
                    {
                        int totalScore = rangedScore + elevBonus + aooPenalty - surfacePenalty - tile.PathCost;
                        if (totalScore > bestScore)
                        {
                            bestScore = totalScore;
                            bestKite = new AiDecision(
                                CombatIntentActionType.MoveAndRanged,
                                "MoveAndRanged",
                                rangedTarget.Position,
                                rangedTarget.Id,
                                tile.Coord);
                        }
                    }
                }
            }

            return bestKite != null;
        }

        private static bool TryFindBestMoveAndCast(
            TacticalCombatSession session,
            CombatantState actor,
            IReadOnlyList<ReachableTileInfo> reachable,
            out AiDecision? bestDecision)
        {
            bestDecision = null;
            int bestScore = int.MinValue;

            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                if (TryFindBestSpell(
                        session,
                        actor,
                        tile.Coord,
                        ignoreActionBudget: true,
                        out string? spellKey,
                        out GridCoord spellCenter,
                        out string targetId,
                        out bool isHeal,
                        out int spellScore) &&
                    spellKey != null)
                {
                    int elevBonus = session.Grid.GetElevation(tile.Coord.X, tile.Coord.Y) * 15;
                    int aooPenalty = tile.ProvokesAoO ? -30 : 15;
                    int surfacePenalty = GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                    int score = spellScore + elevBonus + aooPenalty - surfacePenalty - tile.PathCost;

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestDecision = new AiDecision(
                            isHeal ? CombatIntentActionType.HealAlly : CombatIntentActionType.MoveAndCast,
                            isHeal ? "MoveAndHeal" : "MoveAndCast",
                            spellCenter,
                            targetId,
                            tile.Coord,
                            spellKey);
                    }
                }
            }

            return bestDecision != null;
        }

        private static bool TryFindBestMoveAndRanged(
            TacticalCombatSession session,
            CombatantState actor,
            IReadOnlyList<ReachableTileInfo> reachable,
            List<CombatantState> enemies,
            out AiDecision? bestDecision,
            int? requireHigherElevationThan = null,
            bool requireApForShot = false)
        {
            bestDecision = null;
            int bestScore = int.MinValue;
            int elevMult = actor.HasSpecialAbility("high_ground_seeker") ? 35 : 15;

            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                int tileElev = session.Grid.GetElevation(tile.Coord.X, tile.Coord.Y);
                if (requireHigherElevationThan.HasValue && tileElev <= requireHigherElevationThan.Value)
                {
                    continue;
                }

                if (requireApForShot && (actor.Economy.IsUnifiedApMode
                    ? tile.PathCost + actor.RangedApCost > actor.Economy.CurrentAp
                    : (tile.PathCost > actor.Economy.MoveRemaining || !actor.Economy.HasApFor(actor.RangedApCost))))
                {
                    continue;
                }

                CombatantState? target = PickBestRangedTarget(
                    session,
                    actor,
                    tile.Coord,
                    enemies,
                    ignoreActionBudget: true,
                    out int rangedScore);
                if (target == null)
                {
                    continue;
                }

                int minDist = MinChebyshevDistance(tile.Coord, enemies);
                int safeDistBonus = minDist >= 2 ? 35 : -20;
                int elevBonus = tileElev * elevMult;
                int aooPenalty = tile.ProvokesAoO ? -30 : 15;
                int surfacePenalty = GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                int score = rangedScore + safeDistBonus + elevBonus + aooPenalty - surfacePenalty - tile.PathCost;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestDecision = new AiDecision(
                        CombatIntentActionType.MoveAndRanged,
                        "MoveAndRanged",
                        target.Position,
                        target.Id,
                        tile.Coord);
                }
            }

            return bestDecision != null;
        }

        private static bool TryPickBestCleaveAt(
            TacticalCombatSession session,
            CombatantState actor,
            GridCoord fromPos,
            List<CombatantState> enemies,
            bool ignoreActionBudget,
            out CombatantState? bestPrimary,
            out CombatantState? bestSecondary)
        {
            bestPrimary = null;
            bestSecondary = null;
            int bestScore = int.MinValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                CombatantState primary = enemies[i];
                if (!primary.IsAlive || fromPos.ChebyshevDistance(primary.Position) != 1)
                {
                    continue;
                }

                TacticalAttackPreview preview = session.PreviewMeleeAttackInternal(
                    actor.Id,
                    primary.Id,
                    fromPos,
                    ignoreActionBudget);
                if (!preview.CanExecute)
                {
                    continue;
                }

                for (int j = 0; j < enemies.Count; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    CombatantState secondary = enemies[j];
                    if (!secondary.IsAlive ||
                        fromPos.ChebyshevDistance(secondary.Position) != 1 ||
                        primary.Position.ChebyshevDistance(secondary.Position) > 2)
                    {
                        continue;
                    }

                    int score = preview.HitChancePct +
                                (preview.IsFlanking ? 25 : 0) +
                                (100 - Math.Min(99, primary.Hp)) +
                                (100 - Math.Min(99, secondary.Hp));
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestPrimary = primary;
                        bestSecondary = secondary;
                    }
                }
            }

            return bestPrimary != null && bestSecondary != null;
        }

        private static bool TryPickBestMoveAndCleave(
            TacticalCombatSession session,
            CombatantState actor,
            IReadOnlyList<ReachableTileInfo> reachable,
            List<CombatantState> enemies,
            bool ignoreBudget,
            out AiDecision? bestDecision)
        {
            bestDecision = null;
            int bestScore = int.MinValue;

            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                if (!ignoreBudget && (actor.Economy.IsUnifiedApMode
                    ? tile.PathCost + actor.MeleeApCost > actor.Economy.CurrentAp
                    : (tile.PathCost > actor.Economy.MoveRemaining || !actor.Economy.HasApFor(actor.MeleeApCost))))
                {
                    continue;
                }

                if (!TryPickBestCleaveAt(
                        session,
                        actor,
                        tile.Coord,
                        enemies,
                        ignoreActionBudget: true,
                        out CombatantState? primary,
                        out CombatantState? secondary) ||
                    primary == null ||
                    secondary == null)
                {
                    continue;
                }

                int surfacePenalty = GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                int aooPenalty = tile.ProvokesAoO ? -30 : 20;
                int score = 200 +
                            (100 - Math.Min(99, primary.Hp)) +
                            (100 - Math.Min(99, secondary.Hp)) +
                            aooPenalty -
                            surfacePenalty -
                            tile.PathCost;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestDecision = new AiDecision(
                        CombatIntentActionType.MoveAndAttack,
                        "Cleave",
                        primary.Position,
                        primary.Id,
                        tile.Coord,
                        telegraphedTiles: new[] { primary.Position, secondary.Position });
                }
            }

            return bestDecision != null;
        }

        private static bool TryPickBestTonguePull(
            TacticalCombatSession session,
            CombatantState actor,
            List<CombatantState> enemies,
            bool ignoreBudget,
            out CombatantState? bestTarget,
            out GridCoord bestPullDest)
        {
            bestTarget = null;
            bestPullDest = actor.Position;

            if (!ignoreBudget && !actor.Economy.HasSlot(CombatActionSlot.BonusAction))
            {
                return false;
            }

            int bestScore = int.MinValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                CombatantState enemy = enemies[i];
                if (!enemy.IsAlive)
                {
                    continue;
                }

                int dist = actor.Position.ChebyshevDistance(enemy.Position);
                if (dist < 2 || dist > 4)
                {
                    continue;
                }

                LosResult los = session.CheckLineOfSight(actor.Position, enemy.Position, includeSteamObscuration: true);
                if (los.Kind == LosKind.Blocked)
                {
                    continue;
                }

                GridCoord? pullDest = session.FindTonguePullDestination(actor.Position, enemy.Position);
                if (!pullDest.HasValue || pullDest.Value == enemy.Position)
                {
                    continue;
                }

                int score = 50 + (100 - Math.Min(99, enemy.Hp));
                SurfaceType destSurf = session.Grid.GetSurface(pullDest.Value.X, pullDest.Value.Y);
                switch (destSurf)
                {
                    case SurfaceType.Fire:
                        score += 80;
                        break;
                    case SurfaceType.ElectrifiedWater:
                        score += 70;
                        break;
                    case SurfaceType.Poison:
                        score += 60;
                        break;
                    case SurfaceType.Ice:
                        score += 40;
                        break;
                }

                int enemyElev = session.Grid.GetElevation(enemy.Position.X, enemy.Position.Y);
                int destElev = session.Grid.GetElevation(pullDest.Value.X, pullDest.Value.Y);
                if (enemyElev > destElev)
                {
                    score += 60 * (enemyElev - destElev);
                }

                if (enemy.PrefersRanged)
                {
                    score += 30;
                }

                if (pullDest.Value.ChebyshevDistance(actor.Position) == 1)
                {
                    score += 25;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestTarget = enemy;
                    bestPullDest = pullDest.Value;
                }
            }

            return bestTarget != null;
        }

        private static bool TryPickBestApproachTile(
            TacticalCombatSession session,
            CombatantState actor,
            IReadOnlyList<ReachableTileInfo> reachable,
            List<CombatantState> enemies,
            out ReachableTileInfo? bestAttackTile,
            out CombatantState? bestAttackTarget,
            out ReachableTileInfo? bestApproach)
        {
            bestAttackTile = null;
            bestAttackTarget = null;
            bestApproach = null;

            if (reachable.Count == 0)
            {
                return false;
            }

            int bestAttackScore = int.MinValue;
            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                int surfacePenalty = GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                for (int e = 0; e < enemies.Count; e++)
                {
                    CombatantState enemy = enemies[e];
                    if (!enemy.IsAlive || tile.Coord.ChebyshevDistance(enemy.Position) != 1)
                    {
                        continue;
                    }

                    bool flanking = session.IsFlanking(actor.Id, enemy.Id, tile.Coord);
                    int elevDiff = session.Grid.GetElevation(tile.Coord.X, tile.Coord.Y) -
                                   session.Grid.GetElevation(enemy.Position.X, enemy.Position.Y);
                    int score = (flanking ? 50 : 0) +
                                (elevDiff > 0 ? 20 : 0) +
                                (enemy.IsProne ? 20 : 0) +
                                (tile.ProvokesAoO ? -30 : 20) +
                                (100 - Math.Min(99, enemy.Hp)) -
                                surfacePenalty -
                                tile.PathCost;
                    if (score > bestAttackScore)
                    {
                        bestAttackScore = score;
                        bestAttackTile = tile;
                        bestAttackTarget = enemy;
                    }
                }
            }

            if (bestAttackTile != null)
            {
                return true;
            }

            int bestDist = int.MaxValue;
            int bestPenalty = int.MaxValue;
            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                int minEnemyDist = int.MaxValue;
                for (int e = 0; e < enemies.Count; e++)
                {
                    if (!enemies[e].IsAlive)
                    {
                        continue;
                    }

                    int d = tile.Coord.ManhattanDistance(enemies[e].Position);
                    if (d < minEnemyDist)
                    {
                        minEnemyDist = d;
                    }
                }

                int penalty = (tile.ProvokesAoO ? 20 : 0) + GetSurfaceRiskPenalty(session.Grid, tile.Coord);
                if (minEnemyDist < bestDist ||
                    (minEnemyDist == bestDist && penalty < bestPenalty) ||
                    (minEnemyDist == bestDist && penalty == bestPenalty && tile.PathCost < (bestApproach?.PathCost ?? int.MaxValue)))
                {
                    bestDist = minEnemyDist;
                    bestPenalty = penalty;
                    bestApproach = tile;
                }
            }

            if (bestApproach != null)
            {
                int currentNearest = int.MaxValue;
                for (int e = 0; e < enemies.Count; e++)
                {
                    if (enemies[e].IsAlive)
                    {
                        currentNearest = Math.Min(currentNearest, actor.Position.ManhattanDistance(enemies[e].Position));
                    }
                }

                if (bestDist < currentNearest)
                {
                    return true;
                }

                bestApproach = null;
            }

            return false;
        }

        private static CombatantState? PickBestMeleeTarget(
            TacticalCombatSession session,
            CombatantState actor,
            GridCoord fromPos,
            List<CombatantState> enemies,
            bool ignoreActionBudget,
            out int bestScore)
        {
            CombatantState? best = null;
            bestScore = int.MinValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                CombatantState enemy = enemies[i];
                if (!enemy.IsAlive || fromPos.ChebyshevDistance(enemy.Position) != 1)
                {
                    continue;
                }

                TacticalAttackPreview preview = session.PreviewMeleeAttackInternal(
                    actor.Id,
                    enemy.Id,
                    fromPos,
                    ignoreActionBudget);
                if (!preview.CanExecute)
                {
                    continue;
                }

                int score = preview.HitChancePct +
                            (preview.IsFlanking ? 25 : 0) +
                            (enemy.IsProne ? 20 : 0) +
                            (100 - Math.Min(99, enemy.Hp));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = enemy;
                }
            }

            return best;
        }

        private static CombatantState? PickBestRangedTarget(
            TacticalCombatSession session,
            CombatantState actor,
            GridCoord fromPos,
            List<CombatantState> enemies,
            bool ignoreActionBudget,
            out int bestScore)
        {
            CombatantState? best = null;
            bestScore = int.MinValue;

            for (int i = 0; i < enemies.Count; i++)
            {
                CombatantState enemy = enemies[i];
                if (!enemy.IsAlive)
                {
                    continue;
                }

                TacticalAttackPreview preview = session.PreviewRangedAttackInternal(
                    actor.Id,
                    enemy.Id,
                    fromPos,
                    ignoreActionBudget);
                if (!preview.CanExecute)
                {
                    continue;
                }

                int score = preview.HitChancePct + (100 - Math.Min(99, enemy.Hp));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = enemy;
                }
            }

            return best;
        }

        private static GridCoord? PickBestFleeCoord(
            IReadOnlyList<ReachableTileInfo> reachable,
            List<CombatantState> enemies)
        {
            if (reachable.Count == 0)
            {
                return null;
            }

            ReachableTileInfo? best = null;
            int bestMinDist = -1;
            for (int r = 0; r < reachable.Count; r++)
            {
                ReachableTileInfo tile = reachable[r];
                int minD = MinChebyshevDistance(tile.Coord, enemies);
                if (minD > bestMinDist)
                {
                    bestMinDist = minD;
                    best = tile;
                }
            }

            return best?.Coord;
        }

        private static HashSet<GridCoord> BuildCandidateSpellCenters(CombatGrid grid, List<CombatantState> enemies)
        {
            HashSet<GridCoord> centers = new HashSet<GridCoord>();
            for (int e = 0; e < enemies.Count; e++)
            {
                GridCoord pos = enemies[e].Position;
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int cx = pos.X + dx;
                        int cy = pos.Y + dy;
                        if (grid.InBounds(cx, cy) && !grid.BlocksLos(cx, cy))
                        {
                            centers.Add(new GridCoord(cx, cy));
                        }
                    }
                }
            }

            return centers;
        }

        private static int ScoreSpellSurfaceCombo(
            CombatGrid grid,
            IReadOnlyList<GridCoord> tiles,
            string damageType)
        {
            if (string.IsNullOrWhiteSpace(damageType))
            {
                return 0;
            }

            string dt = damageType.Trim().ToLowerInvariant();
            bool isHeat = dt == "heat" || dt == "fire";
            bool isCold = dt == "cold" || dt == "ice" || dt == "frost";
            bool isElec = dt == "electrical" || dt == "electric" || dt == "shock" || dt == "lightning";

            int bonus = 0;
            for (int i = 0; i < tiles.Count; i++)
            {
                SurfaceType surf = grid.GetSurface(tiles[i].X, tiles[i].Y);
                if (isHeat && surf == SurfaceType.Oil)
                {
                    bonus += 25;
                }
                else if (isCold && surf == SurfaceType.Water)
                {
                    bonus += 15;
                }
                else if (isElec && surf == SurfaceType.Water)
                {
                    bonus += 20;
                }
            }

            return bonus;
        }

        private static int GetSurfaceRiskPenalty(CombatGrid grid, GridCoord coord)
        {
            return grid.GetSurface(coord.X, coord.Y) switch
            {
                SurfaceType.Fire => 40,
                SurfaceType.ElectrifiedWater => 35,
                SurfaceType.Poison => 25,
                SurfaceType.Ice => 10,
                _ => 0
            };
        }

        private static int MinChebyshevDistance(GridCoord pos, List<CombatantState> units)
        {
            int minD = int.MaxValue;
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].IsAlive)
                {
                    int d = pos.ChebyshevDistance(units[i].Position);
                    if (d < minD)
                    {
                        minD = d;
                    }
                }
            }

            return minD;
        }

        private static CombatantState? FindNearestEnemy(GridCoord pos, List<CombatantState> enemies)
        {
            CombatantState? best = null;
            int bestD = int.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                if (!enemies[i].IsAlive)
                {
                    continue;
                }

                int d = pos.ManhattanDistance(enemies[i].Position);
                if (d < bestD)
                {
                    bestD = d;
                    best = enemies[i];
                }
            }

            return best;
        }

        private static bool ShouldTriggerTelegraphThisTurn(int roundNumber, int turnNumber, string actorId)
        {
            unchecked
            {
                int hash = (roundNumber * 73856093) ^ (turnNumber * 19349663);
                if (!string.IsNullOrEmpty(actorId))
                {
                    for (int i = 0; i < actorId.Length; i++)
                    {
                        hash = (hash * 31) + actorId[i];
                    }
                }

                int pct = ((hash & 0x7FFFFFFF) % 100) + 1;
                return pct <= 30;
            }
        }

        private static CombatActionResult ExecuteTelegraphedMove(
            TacticalCombatSession session,
            CombatantState actor,
            List<CombatantState> enemies)
        {
            string skillName = actor.TelegraphedSkillName;
            CombatantState? target = !string.IsNullOrWhiteSpace(actor.TelegraphedTargetId)
                ? session.GetCombatant(actor.TelegraphedTargetId)
                : null;
            if (target == null || !target.IsAlive)
            {
                target = FindNearestEnemy(actor.Position, enemies);
            }

            actor.ClearTelegraph();
            if (target == null || !target.IsAlive)
            {
                return new CombatActionResult(true, $"{actor.Name} releases {skillName}, but finds no target.");
            }

            bool isRangedSkill = string.Equals(skillName, "Venom Volley", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(skillName, "Dark Ritual", StringComparison.OrdinalIgnoreCase);

            if (!isRangedSkill && actor.Position.ChebyshevDistance(target.Position) > 1)
            {
                IReadOnlyList<ReachableTileInfo> reachable = session.GetReachableTilesInternal(actor.Id, ignoreMoveRemaining: false);
                ReachableTileInfo? stepTo = null;
                int bestDist = actor.Position.ChebyshevDistance(target.Position);
                for (int i = 0; i < reachable.Count; i++)
                {
                    int d = reachable[i].Coord.ChebyshevDistance(target.Position);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        stepTo = reachable[i];
                    }
                }

                if (stepTo != null)
                {
                    session.TryMoveTo(stepTo.Coord);
                    if (session.Outcome != CombatOutcome.InProgress || !actor.IsConscious)
                    {
                        return new CombatActionResult(true, $"{actor.Name} was stopped before unleashing {skillName}.");
                    }
                }
            }

            if (!isRangedSkill && actor.Position.ChebyshevDistance(target.Position) > 1)
            {
                string missMsg = $"{actor.Name} unleashes {skillName}, but {target.Name} is out of reach!";
                session.AppendLog(actor.Id, actor.Name, "TelegraphStrike", missMsg, new[] { target.Id });
                return new CombatActionResult(true, missMsg);
            }

            DiceSpec baseDice = DiceSpec.TryParse(
                isRangedSkill && !string.IsNullOrWhiteSpace(actor.RangedDice) ? actor.RangedDice : actor.WeaponDice,
                out DiceSpec parsed)
                ? parsed
                : DiceSpec.Parse("1d6");

            int rawBase = Math.Max(2, baseDice.Roll(session.Roller) + Math.Max(0, actor.DamageBonus));
            int chargedDamage = Math.Max(2, (int)Math.Round(rawBase * 1.5, MidpointRounding.AwayFromZero));

            bool wasAlive = target.IsAlive;
            target.Hp = Math.Max(0, target.Hp - chargedDamage);
            actor.CombatDamageDealt += chargedDamage;
            if (wasAlive && !target.IsAlive)
            {
                actor.CombatKills++;
            }

            if (target.IsAlive && string.Equals(skillName, "Venom Volley", StringComparison.OrdinalIgnoreCase))
            {
                target.Conditions.Apply(CharConditionId.Poisoned, 2, 2, 25, canRecoverBySave: true, 10);
            }

            string msg = $"{actor.Name} unleashes charged {skillName} on {target.Name} for {chargedDamage} damage (1.5x)!";
            session.AppendLog(actor.Id, actor.Name, "TelegraphStrike", msg, new[] { target.Id }, damageDealt: chargedDamage);
            return new CombatActionResult(true, msg, damageDealt: chargedDamage);
        }

        private static List<CombatantState> CollectLivingBySide(TacticalCombatSession session, CombatSide side)
        {
            List<CombatantState> list = new List<CombatantState>();
            for (int i = 0; i < session.Combatants.Count; i++)
            {
                CombatantState c = session.Combatants[i];
                if (c.IsAlive && c.Side == side)
                {
                    list.Add(c);
                }
            }

            return list;
        }
    }
}
