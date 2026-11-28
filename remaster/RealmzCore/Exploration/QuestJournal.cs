using System;
using System.Collections.Generic;
using RealmzCore.Data;

namespace RealmzCore.Exploration
{
    public enum QuestStatus
    {
        Available = 0,
        Active = 1,
        ReadyToTurnIn = 2,
        Completed = 3
    }

    public sealed class ActiveQuestObjective
    {
        public ActiveQuestObjective(
            string questId,
            string title,
            QuestStatus status,
            string objectiveText,
            string optionalLeadHint,
            string targetMapId,
            GridCoord? targetCoord,
            int progressCurrent,
            int progressTarget,
            bool isStoryQuest,
            string rewardSummary)
        {
            QuestId = questId ?? string.Empty;
            Title = title ?? string.Empty;
            Status = status;
            ObjectiveText = objectiveText ?? string.Empty;
            OptionalLeadHint = optionalLeadHint ?? string.Empty;
            TargetMapId = targetMapId ?? string.Empty;
            TargetCoord = targetCoord;
            ProgressCurrent = Math.Max(0, progressCurrent);
            ProgressTarget = Math.Max(1, progressTarget);
            IsStoryQuest = isStoryQuest;
            RewardSummary = rewardSummary ?? string.Empty;
        }

        public string QuestId { get; }
        public string Title { get; }
        public QuestStatus Status { get; }
        public string ObjectiveText { get; }
        public string OptionalLeadHint { get; }
        public string TargetMapId { get; }
        public GridCoord? TargetCoord { get; }
        public int ProgressCurrent { get; }
        public int ProgressTarget { get; }
        public bool IsStoryQuest { get; }
        public string RewardSummary { get; }
    }

    public sealed class QuestProgressSnapshotEntry
    {
        public QuestProgressSnapshotEntry()
        {
        }

        public QuestProgressSnapshotEntry(string questId, int progress, bool accepted, bool completed)
        {
            QuestId = questId ?? string.Empty;
            Progress = Math.Max(0, progress);
            Accepted = accepted;
            Completed = completed;
        }

        public string QuestId { get; set; } = string.Empty;
        public int Progress { get; set; }
        public bool Accepted { get; set; }
        public bool Completed { get; set; }
    }

    public sealed class StoryQuestDefinition
    {
        public static readonly StoryQuestDefinition ShadowBeneathBywater = new StoryQuestDefinition(
            questId: "quest_shadow_beneath_bywater",
            title: "Shadow Beneath Bywater",
            giverMapId: "land_0",
            giverCoord: new GridCoord(16, 8),
            acceptFlag: "quest_shadow_accepted",
            optionalLeadFlag: "heard_crypt_rumor",
            objectiveDoneFlag: "crypt_lord_defeated",
            completedFlag: "quest_shadow_completed",
            goldReward: 250,
            xpReward: 300,
            rewardItemId: 913,
            rewardSummary: "250g | 300 XP | Consecrated Buckler");

        public StoryQuestDefinition(
            string questId,
            string title,
            string giverMapId,
            GridCoord giverCoord,
            string acceptFlag,
            string optionalLeadFlag,
            string objectiveDoneFlag,
            string completedFlag,
            int goldReward,
            int xpReward,
            int rewardItemId,
            string rewardSummary)
        {
            QuestId = questId ?? string.Empty;
            Title = title ?? string.Empty;
            GiverMapId = giverMapId ?? string.Empty;
            GiverCoord = giverCoord;
            AcceptFlag = acceptFlag ?? string.Empty;
            OptionalLeadFlag = optionalLeadFlag ?? string.Empty;
            ObjectiveDoneFlag = objectiveDoneFlag ?? string.Empty;
            CompletedFlag = completedFlag ?? string.Empty;
            GoldReward = Math.Max(0, goldReward);
            XpReward = Math.Max(0, xpReward);
            RewardItemId = Math.Max(0, rewardItemId);
            RewardSummary = rewardSummary ?? string.Empty;
        }

        public string QuestId { get; }
        public string Title { get; }
        public string GiverMapId { get; }
        public GridCoord GiverCoord { get; }
        public string AcceptFlag { get; }
        public string OptionalLeadFlag { get; }
        public string ObjectiveDoneFlag { get; }
        public string CompletedFlag { get; }
        public int GoldReward { get; }
        public int XpReward { get; }
        public int RewardItemId { get; }
        public string RewardSummary { get; }

        public ActiveQuestObjective EvaluateObjective(IReadOnlyCollection<string> scenarioFlags, string currentMapId)
        {
            bool hasCompleted = HasFlag(scenarioFlags, CompletedFlag);
            bool hasObjectiveDone = HasFlag(scenarioFlags, ObjectiveDoneFlag);
            bool hasAccepted = HasFlag(scenarioFlags, AcceptFlag);
            bool hasOptionalLead = HasFlag(scenarioFlags, OptionalLeadFlag);
            bool onDungeon = string.Equals(currentMapId?.Trim(), "dungeon_0", StringComparison.OrdinalIgnoreCase);

            if (hasCompleted)
            {
                return new ActiveQuestObjective(
                    questId: QuestId,
                    title: Title,
                    status: QuestStatus.Completed,
                    objectiveText: "Crypt Lord vanquished and Magistrate rewarded the party.",
                    optionalLeadHint: string.Empty,
                    targetMapId: "land_0",
                    targetCoord: null,
                    progressCurrent: 1,
                    progressTarget: 1,
                    isStoryQuest: true,
                    rewardSummary: RewardSummary);
            }

            if (hasObjectiveDone)
            {
                return new ActiveQuestObjective(
                    questId: QuestId,
                    title: Title,
                    status: QuestStatus.ReadyToTurnIn,
                    objectiveText: onDungeon
                        ? "Exit Bywater Cavern (33, 72) & turn in to Magistrate (16, 8)."
                        : "Return to Magistrate's Post in Bywater (16, 8) to claim reward.",
                    optionalLeadHint: string.Empty,
                    targetMapId: onDungeon ? "dungeon_0" : "land_0",
                    targetCoord: onDungeon ? new GridCoord(33, 72) : new GridCoord(16, 8),
                    progressCurrent: 1,
                    progressTarget: 1,
                    isStoryQuest: true,
                    rewardSummary: RewardSummary);
            }

            if (hasAccepted)
            {
                string leadHint = hasOptionalLead
                    ? "Inn Rumor Learned: Crypt Lord weak to Holy, Blunt & Fire."
                    : "Optional: Ask Bywater Inn travelers (10, 12) for crypt weaknesses.";
                return new ActiveQuestObjective(
                    questId: QuestId,
                    title: Title,
                    status: QuestStatus.Active,
                    objectiveText: onDungeon
                        ? "Slay the Crypt Lord in the Sanctum (75, 10)."
                        : "Enter Bywater Cavern Portal (89, 48) & slay the Crypt Lord.",
                    optionalLeadHint: leadHint,
                    targetMapId: onDungeon ? "dungeon_0" : "land_0",
                    targetCoord: onDungeon ? new GridCoord(75, 10) : new GridCoord(89, 48),
                    progressCurrent: 0,
                    progressTarget: 1,
                    isStoryQuest: true,
                    rewardSummary: RewardSummary);
            }

            return new ActiveQuestObjective(
                questId: QuestId,
                title: Title,
                status: QuestStatus.Available,
                objectiveText: "Inspect Magistrate's Dispatch at Bywater Plaza (16, 8) or accept in Journal.",
                optionalLeadHint: hasOptionalLead
                    ? "Inn Rumor Learned: Crypt Lord weak to Holy, Blunt & Fire."
                    : "Optional: Visit Bywater Inn (10, 12) for crypt rumors.",
                targetMapId: "land_0",
                targetCoord: new GridCoord(16, 8),
                progressCurrent: 0,
                progressTarget: 1,
                isStoryQuest: true,
                rewardSummary: RewardSummary);
        }

        private static bool HasFlag(IReadOnlyCollection<string>? scenarioFlags, string flag)
        {
            if (scenarioFlags == null || string.IsNullOrWhiteSpace(flag))
            {
                return false;
            }

            if (scenarioFlags is HashSet<string> set && set.Comparer == StringComparer.OrdinalIgnoreCase)
            {
                return set.Contains(flag);
            }

            foreach (string entry in scenarioFlags)
            {
                if (string.Equals(entry?.Trim(), flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }

    public sealed class QuestJournalState
    {
        private readonly HashSet<string> _scenarioFlags;
        private readonly IReadOnlyList<QuestDefinition> _bounties;
        private readonly HashSet<string> _acceptedBounties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _completedBounties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, int> _bountyKills = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public QuestJournalState(HashSet<string> scenarioFlags, BalanceOverrides? balanceOverrides = null)
        {
            _scenarioFlags = scenarioFlags ?? throw new ArgumentNullException(nameof(scenarioFlags));
            _bounties = QuestCatalog.GetNoticeBoardBounties(balanceOverrides);
        }

        public StoryQuestDefinition PrimaryStoryQuest => StoryQuestDefinition.ShadowBeneathBywater;
        public IReadOnlyList<QuestDefinition> Bounties => _bounties;

        public ActiveQuestObjective GetStoryQuestObjective(string currentMapId)
        {
            return PrimaryStoryQuest.EvaluateObjective(_scenarioFlags, currentMapId ?? string.Empty);
        }

        public bool AcceptStoryQuest()
        {
            if (_scenarioFlags.Contains(PrimaryStoryQuest.CompletedFlag) ||
                _scenarioFlags.Contains(PrimaryStoryQuest.AcceptFlag))
            {
                return false;
            }

            _scenarioFlags.Add(PrimaryStoryQuest.AcceptFlag);
            return true;
        }

        public bool TryTurnInStoryQuest(PartyState party, IReadOnlyDictionary<int, ItemDefinition>? items, out string message)
        {
            if (party == null)
            {
                throw new ArgumentNullException(nameof(party));
            }

            if (_scenarioFlags.Contains(PrimaryStoryQuest.CompletedFlag))
            {
                message = "Story quest has already been completed.";
                return false;
            }

            if (!_scenarioFlags.Contains(PrimaryStoryQuest.ObjectiveDoneFlag))
            {
                message = "Defeat the Crypt Lord in Bywater Cavern before turning in this quest.";
                return false;
            }

            if (PrimaryStoryQuest.GoldReward > 0)
            {
                party.Gold += PrimaryStoryQuest.GoldReward;
            }

            AwardXpToParty(party, PrimaryStoryQuest.XpReward);

            string itemLabel = string.Empty;
            if (PrimaryStoryQuest.RewardItemId > 0)
            {
                ItemDefinition? def = null;
                items?.TryGetValue(PrimaryStoryQuest.RewardItemId, out def);
                int charges = def != null ? def.Charges : 0;
                party.AddItemToStash(PrimaryStoryQuest.RewardItemId, 1, isIdentified: true, charges: charges);
                itemLabel = def != null && !string.IsNullOrWhiteSpace(def.Name)
                    ? def.Name
                    : "Consecrated Buckler";
            }

            _scenarioFlags.Add(PrimaryStoryQuest.AcceptFlag);
            _scenarioFlags.Add(PrimaryStoryQuest.CompletedFlag);

            message = string.IsNullOrEmpty(itemLabel)
                ? $"Completed '{PrimaryStoryQuest.Title}'! Claimed {PrimaryStoryQuest.GoldReward}g and {PrimaryStoryQuest.XpReward} XP."
                : $"Completed '{PrimaryStoryQuest.Title}'! Claimed {PrimaryStoryQuest.GoldReward}g, {PrimaryStoryQuest.XpReward} XP, and {itemLabel}.";
            return true;
        }

        public QuestStatus GetBountyStatus(string questId)
        {
            QuestDefinition? bounty = FindBounty(questId);
            if (bounty == null)
            {
                return QuestStatus.Available;
            }

            if (_completedBounties.Contains(bounty.QuestId))
            {
                return QuestStatus.Completed;
            }

            if (_acceptedBounties.Contains(bounty.QuestId))
            {
                return GetBountyProgress(bounty.QuestId) >= bounty.TargetCount
                    ? QuestStatus.ReadyToTurnIn
                    : QuestStatus.Active;
            }

            return QuestStatus.Available;
        }

        public int GetBountyProgress(string questId)
        {
            QuestDefinition? bounty = FindBounty(questId);
            if (bounty == null)
            {
                return 0;
            }

            if (_completedBounties.Contains(bounty.QuestId))
            {
                return bounty.TargetCount;
            }

            return _bountyKills.TryGetValue(bounty.QuestId, out int count)
                ? Math.Clamp(count, 0, bounty.TargetCount)
                : 0;
        }

        public bool AcceptBounty(string questId)
        {
            QuestDefinition? bounty = FindBounty(questId);
            if (bounty == null)
            {
                return false;
            }

            if (_completedBounties.Contains(bounty.QuestId) || _acceptedBounties.Contains(bounty.QuestId))
            {
                return false;
            }

            _acceptedBounties.Add(bounty.QuestId);
            return true;
        }

        public IReadOnlyList<string> RecordMonsterKill(string monsterIdOrName)
        {
            if (string.IsNullOrWhiteSpace(monsterIdOrName))
            {
                return Array.Empty<string>();
            }

            List<string> newlyReadyTitles = new List<string>();
            for (int i = 0; i < _bounties.Count; i++)
            {
                QuestDefinition bounty = _bounties[i];
                if (!_acceptedBounties.Contains(bounty.QuestId) || _completedBounties.Contains(bounty.QuestId))
                {
                    continue;
                }

                if (!DoesMonsterMatchTarget(bounty.TargetMonsterId, monsterIdOrName))
                {
                    continue;
                }

                int current = GetBountyProgress(bounty.QuestId);
                if (current >= bounty.TargetCount)
                {
                    continue;
                }

                int updated = Math.Min(bounty.TargetCount, current + 1);
                _bountyKills[bounty.QuestId] = updated;
                if (updated >= bounty.TargetCount)
                {
                    newlyReadyTitles.Add(bounty.Title);
                }
            }

            return newlyReadyTitles;
        }

        public bool TryTurnInBounty(string questId, PartyState party, IReadOnlyDictionary<int, ItemDefinition>? items, out string message)
        {
            if (party == null)
            {
                throw new ArgumentNullException(nameof(party));
            }

            QuestDefinition? bounty = FindBounty(questId);
            if (bounty == null)
            {
                message = "Bounty not found.";
                return false;
            }

            QuestStatus status = GetBountyStatus(bounty.QuestId);
            if (status == QuestStatus.Completed)
            {
                message = $"Bounty '{bounty.Title}' has already been completed.";
                return false;
            }

            if (status != QuestStatus.ReadyToTurnIn)
            {
                int current = GetBountyProgress(bounty.QuestId);
                message = $"Bounty '{bounty.Title}' is not ready to turn in ({current}/{bounty.TargetCount}).";
                return false;
            }

            if (bounty.GoldReward > 0)
            {
                party.Gold += bounty.GoldReward;
            }

            AwardXpToParty(party, bounty.XpReward);

            string itemLabel = string.Empty;
            if (bounty.RewardItemId > 0)
            {
                ItemDefinition? def = null;
                items?.TryGetValue(bounty.RewardItemId, out def);
                int charges = def != null ? def.Charges : 0;
                party.AddItemToStash(bounty.RewardItemId, 1, isIdentified: true, charges: charges);
                itemLabel = def != null && !string.IsNullOrWhiteSpace(def.Name)
                    ? def.Name
                    : $"Item #{bounty.RewardItemId}";
            }

            _acceptedBounties.Add(bounty.QuestId);
            _completedBounties.Add(bounty.QuestId);
            _bountyKills[bounty.QuestId] = bounty.TargetCount;

            message = string.IsNullOrEmpty(itemLabel)
                ? $"Claimed '{bounty.Title}': {bounty.GoldReward}g and {bounty.XpReward} XP."
                : $"Claimed '{bounty.Title}': {bounty.GoldReward}g, {bounty.XpReward} XP, and {itemLabel}.";
            return true;
        }

        public ActiveQuestObjective GetPrimaryTrackedObjective(string currentMapId)
        {
            ActiveQuestObjective storyObjective = GetStoryQuestObjective(currentMapId);
            if (storyObjective.Status == QuestStatus.ReadyToTurnIn || storyObjective.Status == QuestStatus.Active)
            {
                return storyObjective;
            }

            for (int i = 0; i < _bounties.Count; i++)
            {
                QuestDefinition bounty = _bounties[i];
                if (GetBountyStatus(bounty.QuestId) == QuestStatus.ReadyToTurnIn)
                {
                    return CreateBountyObjective(bounty, QuestStatus.ReadyToTurnIn, currentMapId);
                }
            }

            for (int i = 0; i < _bounties.Count; i++)
            {
                QuestDefinition bounty = _bounties[i];
                if (GetBountyStatus(bounty.QuestId) == QuestStatus.Active)
                {
                    return CreateBountyObjective(bounty, QuestStatus.Active, currentMapId);
                }
            }

            return storyObjective;
        }

        public IReadOnlyList<QuestProgressSnapshotEntry> ExportSnapshot()
        {
            List<QuestProgressSnapshotEntry> entries = new List<QuestProgressSnapshotEntry>(_bounties.Count + 1);
            bool storyCompleted = _scenarioFlags.Contains(PrimaryStoryQuest.CompletedFlag);
            bool storyAccepted = storyCompleted || _scenarioFlags.Contains(PrimaryStoryQuest.AcceptFlag);
            int storyProgress = (storyCompleted || _scenarioFlags.Contains(PrimaryStoryQuest.ObjectiveDoneFlag)) ? 1 : 0;
            entries.Add(new QuestProgressSnapshotEntry(
                questId: PrimaryStoryQuest.QuestId,
                progress: storyProgress,
                accepted: storyAccepted,
                completed: storyCompleted));

            for (int i = 0; i < _bounties.Count; i++)
            {
                QuestDefinition bounty = _bounties[i];
                bool completed = _completedBounties.Contains(bounty.QuestId);
                bool accepted = completed || _acceptedBounties.Contains(bounty.QuestId);
                int progress = GetBountyProgress(bounty.QuestId);
                entries.Add(new QuestProgressSnapshotEntry(
                    questId: bounty.QuestId,
                    progress: progress,
                    accepted: accepted,
                    completed: completed));
            }

            return entries;
        }

        public void RestoreSnapshot(IEnumerable<QuestProgressSnapshotEntry>? entries)
        {
            _acceptedBounties.Clear();
            _completedBounties.Clear();
            _bountyKills.Clear();

            if (entries == null)
            {
                return;
            }

            foreach (QuestProgressSnapshotEntry entry in entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.QuestId))
                {
                    continue;
                }

                if (string.Equals(entry.QuestId, PrimaryStoryQuest.QuestId, StringComparison.OrdinalIgnoreCase))
                {
                    if (entry.Accepted)
                    {
                        _scenarioFlags.Add(PrimaryStoryQuest.AcceptFlag);
                    }

                    if (entry.Progress > 0)
                    {
                        _scenarioFlags.Add(PrimaryStoryQuest.ObjectiveDoneFlag);
                    }

                    if (entry.Completed)
                    {
                        _scenarioFlags.Add(PrimaryStoryQuest.AcceptFlag);
                        _scenarioFlags.Add(PrimaryStoryQuest.CompletedFlag);
                    }

                    continue;
                }

                QuestDefinition? bounty = FindBounty(entry.QuestId);
                if (bounty == null)
                {
                    continue;
                }

                int clampedProgress = Math.Clamp(entry.Progress, 0, bounty.TargetCount);
                if (entry.Completed)
                {
                    _completedBounties.Add(bounty.QuestId);
                    _acceptedBounties.Add(bounty.QuestId);
                    _bountyKills[bounty.QuestId] = bounty.TargetCount;
                }
                else
                {
                    if (entry.Accepted)
                    {
                        _acceptedBounties.Add(bounty.QuestId);
                    }

                    if (clampedProgress > 0)
                    {
                        _bountyKills[bounty.QuestId] = clampedProgress;
                    }
                }
            }
        }

        private QuestDefinition? FindBounty(string questId)
        {
            if (string.IsNullOrWhiteSpace(questId))
            {
                return null;
            }

            string trimmed = questId.Trim();
            for (int i = 0; i < _bounties.Count; i++)
            {
                if (string.Equals(_bounties[i].QuestId, trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return _bounties[i];
                }
            }

            return null;
        }

        private ActiveQuestObjective CreateBountyObjective(QuestDefinition bounty, QuestStatus status, string currentMapId)
        {
            int progress = GetBountyProgress(bounty.QuestId);
            string rewardSummary = bounty.RewardItemId > 0
                ? $"{bounty.GoldReward}g | {bounty.XpReward} XP | Item #{bounty.RewardItemId}"
                : $"{bounty.GoldReward}g | {bounty.XpReward} XP";

            if (status == QuestStatus.ReadyToTurnIn)
            {
                bool onDungeon = string.Equals(currentMapId?.Trim(), "dungeon_0", StringComparison.OrdinalIgnoreCase);
                return new ActiveQuestObjective(
                    questId: bounty.QuestId,
                    title: bounty.Title,
                    status: QuestStatus.ReadyToTurnIn,
                    objectiveText: onDungeon
                        ? $"Return to Bywater Notice Post (16, 8) to claim '{bounty.Title}'."
                        : $"Turn in '{bounty.Title}' at Bywater Notice Post (16, 8).",
                    optionalLeadHint: bounty.LocationHint,
                    targetMapId: "land_0",
                    targetCoord: new GridCoord(16, 8),
                    progressCurrent: progress,
                    progressTarget: bounty.TargetCount,
                    isStoryQuest: false,
                    rewardSummary: rewardSummary);
            }

            bool isDungeonBounty =
                string.Equals(bounty.TargetMonsterId, "skeletal_warrior", StringComparison.OrdinalIgnoreCase) ||
                bounty.LocationHint.IndexOf("Cavern", StringComparison.OrdinalIgnoreCase) >= 0 ||
                bounty.LocationHint.IndexOf("Dungeon", StringComparison.OrdinalIgnoreCase) >= 0;

            return new ActiveQuestObjective(
                questId: bounty.QuestId,
                title: bounty.Title,
                status: status,
                objectiveText: $"{bounty.Title}: {progress}/{bounty.TargetCount} slain.",
                optionalLeadHint: bounty.LocationHint,
                targetMapId: isDungeonBounty ? "dungeon_0" : "land_0",
                targetCoord: null,
                progressCurrent: progress,
                progressTarget: bounty.TargetCount,
                isStoryQuest: false,
                rewardSummary: rewardSummary);
        }

        private static void AwardXpToParty(PartyState party, int totalXp)
        {
            if (totalXp <= 0 || party.Members.Count == 0)
            {
                return;
            }

            int perMember = totalXp / party.Members.Count;
            int rem = totalXp % party.Members.Count;
            for (int i = 0; i < party.Members.Count; i++)
            {
                int share = perMember + (i < rem ? 1 : 0);
                if (share > 0)
                {
                    party.Members[i].AwardXp(share);
                }
            }
        }

        private static bool DoesMonsterMatchTarget(string targetMonsterId, string monsterIdOrName)
        {
            string[] targetTokens = NormalizeMonsterTokens(targetMonsterId);
            string[] killedTokens = NormalizeMonsterTokens(monsterIdOrName);
            if (targetTokens.Length == 0 || killedTokens.Length == 0)
            {
                return false;
            }

            if (targetTokens.Length == 1)
            {
                string single = targetTokens[0];
                for (int i = 0; i < killedTokens.Length; i++)
                {
                    if (string.Equals(killedTokens[i], single, StringComparison.Ordinal))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (killedTokens.Length < targetTokens.Length)
            {
                return false;
            }

            for (int start = 0; start <= killedTokens.Length - targetTokens.Length; start++)
            {
                bool allMatch = true;
                for (int j = 0; j < targetTokens.Length; j++)
                {
                    if (!string.Equals(killedTokens[start + j], targetTokens[j], StringComparison.Ordinal))
                    {
                        allMatch = false;
                        break;
                    }
                }

                if (allMatch)
                {
                    return true;
                }
            }

            return false;
        }

        private static string[] NormalizeMonsterTokens(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return Array.Empty<string>();
            }

            string trimmed = value!.Trim().ToLowerInvariant();
            List<string> tokens = new List<string>();
            char[] buffer = new char[trimmed.Length];
            int len = 0;

            for (int i = 0; i < trimmed.Length; i++)
            {
                char c = trimmed[i];
                if (char.IsLetterOrDigit(c))
                {
                    buffer[len++] = c;
                }
                else if (len > 0)
                {
                    tokens.Add(CanonicalizeToken(new string(buffer, 0, len)));
                    len = 0;
                }
            }

            if (len > 0)
            {
                tokens.Add(CanonicalizeToken(new string(buffer, 0, len)));
            }

            return tokens.ToArray();
        }

        private static string CanonicalizeToken(string token)
        {
            if (token == "skeleton")
            {
                return "skeletal";
            }

            return token;
        }
    }
}
