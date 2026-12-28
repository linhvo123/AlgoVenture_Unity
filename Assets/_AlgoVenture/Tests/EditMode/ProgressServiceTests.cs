using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using AlgoVenture.Core;
using NUnit.Framework;

namespace AlgoVenture.Tests
{
    public sealed class ProgressServiceTests
    {
        private sealed class Store : IProgressStore
        {
            public ProgressSnapshot Data = new ProgressSnapshot();
            public bool FailSave;
            public int Saves;
            public ProgressSnapshot Load() => Data.Copy();
            public void Save(ProgressSnapshot snapshot)
            {
                if (FailSave) throw new IOException("disk unavailable");
                Saves++;
                Data = snapshot.Copy();
            }
        }

        [Test]
        public void MapDiamondRequiresEveryDifficultyInGuestProgress()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.CompleteBubbleLevel(0);
            progress.CompleteBubbleLevel(2);
            Assert.That(progress.IsCompleted("bubble"), Is.True);
            Assert.That(progress.HasClearedAllLessonRounds("bubble"), Is.False);
            progress.CompleteBubbleLevel(1);
            Assert.That(new ProgressService(store).HasClearedAllLessonRounds("bubble"), Is.True);
        }

        [Test]
        public void MapDiamondUsesTheRequiredStageCountForEachLesson()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyServerCompletions(new[] { "queue-enqueue" });
            progress.ApplyServerCourseStages(new Dictionary<string, int> { ["matrix"] = 2 });
            Assert.That(progress.HasClearedAllLessonRounds("queue-enqueue"), Is.True);
            Assert.That(progress.HasClearedAllLessonRounds("matrix"), Is.False);
            progress.ApplyServerCourseStages(new Dictionary<string, int> { ["matrix"] = 3 });
            Assert.That(progress.HasClearedAllLessonRounds("matrix"), Is.True);
        }

        [Test]
        public void GuestMedalsUseCurrentAvailabilityAndKeepPersistedAwards()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.RecordLocalAchievements(AchievementCatalog.AllFlags, new GameSettings());
            Assert.That(progress.LocalAchievementFlags, Is.Zero);

            var settings = new GameSettings { AchievementAvailability = new() { ["first"] = true, ["region"] = false } };
            progress.RecordLocalAchievements(AchievementCatalog.First | AchievementCatalog.Region, settings);
            Assert.That(progress.LocalAchievementFlags, Is.EqualTo(AchievementCatalog.First));

            progress = new ProgressService(store);
            settings.AchievementAvailability["first"] = false;
            settings.AchievementAvailability["region"] = true;
            progress.RecordLocalAchievements(AchievementCatalog.Region, settings);
            Assert.That(progress.LocalAchievementFlags, Is.EqualTo(AchievementCatalog.First | AchievementCatalog.Region));
        }

        [Test]
        public void LocalMilestonesRequireFullSandboxRoundAndPersistBothHighBits()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            var settings = new GameSettings { AchievementAvailability = new()
            {
                ["sandbox-first"] = true, ["sandbox-perfect"] = false
            } };
            long SandboxFlag(string id)
            {
                for (int i = 0; i < AchievementCatalog.Definitions.Count; i++)
                    if (AchievementCatalog.Definitions[i].Id == id) return 1L << i;
                throw new ArgumentException(id);
            }

            Assert.That(AchievementCatalog.EligibleSandbox(10, 9, 9), Is.Zero);
            long first = SandboxFlag("sandbox-first"), perfect = SandboxFlag("sandbox-perfect");
            Assert.That(AchievementCatalog.EligibleSandbox(10, 10, 0), Is.EqualTo(first));
            progress.RecordLocalAchievements(AchievementCatalog.EligibleSandbox(10, 10, 10), settings);
            Assert.That(new ProgressService(store).LocalAchievementFlags, Is.EqualTo(first));
            settings.AchievementAvailability["sandbox-perfect"] = true;
            progress.RecordLocalAchievements(AchievementCatalog.EligibleSandbox(10, 10, 10), settings);
            Assert.That(new ProgressService(store).LocalAchievementFlags, Is.EqualTo(first | perfect));
        }

        [Test]
        public void GuestMapMilestonesUseDistinctTopicCompletionAndHistoricalStreak()
        {
            var profile = new PlayerProfile("Player", "fox", avatarImage: null, practiceDays: new[]
            {
                "2026-01-01", "2026-01-02", "2026-01-02", "2026-01-03", "2026-01-09"
            });
            Assert.That(profile.LongestStreak(), Is.EqualTo(3));

            long flags = AchievementCatalog.EligibleMap(5, 36, new[] { "stack" }, profile.LongestStreak(),
                id => id is "linear" or "binary");
            var ids = new List<string>();
            for (int i = 0; i < AchievementCatalog.Definitions.Count; i++)
                if ((flags & (1L << i)) != 0) ids.Add(AchievementCatalog.Definitions[i].Id);
            Assert.That(ids, Is.EquivalentTo(new[] { "first", "region", "streak", "lessons-5", "topic-stack", "search-master", "streak-2" }));
        }


        [Test]
        public void GameAcceptsOnlyFixedAchievementIdsAndUsesLocalMedalDefinitions()
        {
            var awards = AchievementCatalog.FromServer(new[]
            {
                new EarnedAchievement { Id = "custom-achievement", Name = "Custom award" },
                new EarnedAchievement { Id = "first", Name = "Edited title", Icon = "all" },
                new EarnedAchievement { Id = "first" }
            });
            Assert.That(awards, Has.Length.EqualTo(1));
            Assert.That(awards[0].Name, Is.EqualTo("Bước đầu tiên"));
            Assert.That(awards[0].Icon, Is.EqualTo("first"));
        }


        [Test]
        public void GuestBubbleTrialCarriesExistingLevelsAndRetiresOnlyAfterAMatchingTransfer()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.SetGuestName("Player");
            progress.CompleteBubbleLevel(0);
            progress.CompleteBubbleLevel(1);
            var trial = progress.GuestBubbleTrialForRegistration();
            Assert.That(trial.CompletedLevels, Is.EqualTo(3));
            var reopened = new ProgressService(store);
            Assert.That(reopened.GuestBubbleTrialForRegistration().Id, Is.EqualTo(trial.Id));
            reopened.RetireGuestBubbleTrial(Guid.NewGuid());
            Assert.That(reopened.NextBubbleLevel, Is.EqualTo(2));
            reopened.RetireGuestBubbleTrial(trial.Id);
            Assert.That(new ProgressService(store).NextBubbleLevel, Is.Zero);
            Assert.That(reopened.GuestName, Is.EqualTo("Player"));
            Assert.That(reopened.StartGuestBubbleTrial(), Is.Not.EqualTo(trial.Id));
        }

        [TestCase(0, 0)]
        [TestCase(1, 1)]
        [TestCase(2, 0)]
        [TestCase(3, 2)]
        [TestCase(4, 0)]
        [TestCase(5, 1)]
        [TestCase(6, 0)]
        [TestCase(7, 2)]
        public void BubbleDifficultyAccessUsesTheFirstMissingPrerequisite(int mask, int availableThrough)
        {
            var store = new Store();
            var guest = new ProgressService(store);
            for (int level = 0; level < 3; level++)
                if ((mask & (1 << level)) != 0) guest.CompleteBubbleLevel(level);
            guest = new ProgressService(store);
            var account = new ProgressService(new Store());
            account.ApplyServerCompletions(mask == 0 ? Array.Empty<string>() : new[] { "bubble" },
                bubbleDifficulties: Enumerable.Range(0, 3).Where(level => (mask & (1 << level)) != 0)
                    .Select(BubbleNextAction.DifficultyKey));
            foreach (var progress in new[] { guest, account })
            for (int level = 0; level < 3; level++)
            {
                Assert.That(progress.CanSelectDifficulty("bubble", level), Is.EqualTo(level <= availableThrough));
                Assert.That(progress.IsBubbleLevelCompleted(level), Is.EqualTo((mask & (1 << level)) != 0));
            }
        }

        [Test]
        public void BubbleMediumContinuesToHardEvenWhenHardWasAlreadyCompleted()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "hard" });
            progress.ApplyServerMapProgress(new[] { "bubble" }, new[] { "bubble", "selection" }, Array.Empty<string>());
            Assert.That(progress.NextBubbleLevel, Is.EqualTo(1));
            Assert.That(progress.CanSelectDifficulty("bubble", 2), Is.False);
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, "bubble", 1), Is.False);

            progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "medium" } });
            Assert.That(progress.NextBubbleLevel, Is.EqualTo(2));
            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "medium", "hard" });
            progress.ApplyServerMapProgress(Array.Empty<string>(), new[] { "bubble" }, Array.Empty<string>());
            Assert.That(progress.HasMapLessonAccess("selection"), Is.True);
            Assert.That(progress.CanSelectDifficulty("bubble", 2), Is.True);
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, "bubble", 1), Is.False);
            Assert.That(ChallengeProgression.NextDifficulty(progress, "bubble", 1, false), Is.EqualTo(2));
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, "bubble", 2), Is.True);
        }

        [Test]
        public void BubbleEasyReplayOffersMediumBelowTheMinimumWhenMediumWasAlreadyCleared()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyLessonRules(new[] { new LessonRule { Id = "bubble", Published = true, Difficulty = "Hard" } });
            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "hard" });
            Assert.That(ChallengeProgression.NextDifficulty(progress, "bubble", 0, false), Is.EqualTo(2));

            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy", "medium", "hard" });
            Assert.That(ChallengeProgression.NextDifficulty(progress, "bubble", 0, false), Is.EqualTo(1));
        }

        [Test]
        public void AWinIsPersistedOnceAndUnlocksItsDependants()
        {
            var store = new Store(); var progress = new ProgressService(store);
            Assert.That(progress.CanPlay(new[] { "linear" }), Is.False);
            Assert.That(progress.CompleteLesson("linear"), Is.True);
            Assert.That(progress.CompleteLesson("linear"), Is.False);
            Assert.That(progress.CompletedCount, Is.EqualTo(1));
            Assert.That(new ProgressService(store).CanPlay(new[] { "linear" }), Is.True);
        }

        [Test]
        public void BubbleGuestsKeepTheirBestStarsUntilTheTrialIsRetired()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            var trial = progress.StartGuestBubbleTrial();
            progress.CompleteBubbleLevel(0, stars: 2);
            progress.CompleteBubbleLevel(0, stars: 1);
            progress.CompleteBubbleLevel(1, stars: 3);
            var reopened = new ProgressService(store);
            Assert.That(reopened.MapBestStars("bubble", 0), Is.EqualTo(2));
            Assert.That(reopened.MapBestStars("bubble", 1), Is.EqualTo(3));
            Assert.That(reopened.MapBestStars("bubble", 2), Is.Zero);
            reopened.RetireGuestBubbleTrial(trial);
            Assert.That(new ProgressService(store).MapBestStars("bubble", 0), Is.Zero);
        }

        [Test]
        public void ServerStarsNeverRegressWhenAnOlderResponseArrives()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>>
            {
                ["insertion"] = new() { [1] = 3, [2] = 1 }
            });
            progress.ApplyServerMapBestStars(new Dictionary<string, Dictionary<int, int>>
            {
                ["insertion"] = new() { [1] = 1, [2] = 2 }
            });
            Assert.That(progress.MapBestStars("insertion", 0), Is.EqualTo(3));
            Assert.That(progress.MapBestStars("insertion", 1), Is.EqualTo(2));
            Assert.That(progress.MapBestStars("insertion", 2), Is.Zero);
            Assert.That(progress.MapBestStars("selection", 0), Is.Zero);
        }

        [Test]
        public void FailedPersistenceDoesNotCommitOrPublishAWin()
        {
            var store = new Store { FailSave = true }; var progress = new ProgressService(store); int changes = 0;
            progress.Changed += () => changes++;
            Assert.Throws<IOException>(() => progress.CompleteLesson("linear"));
            Assert.That(progress.IsCompleted("linear"), Is.False);
            Assert.That(changes, Is.Zero);
        }

        [Test]
        public void PrerequisitesAloneDoNotGrantAccessToAnUnpublishedLesson()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyLessonRules(new[] { new LessonRule { Id = "dfs", Published = false } });
            Assert.That(progress.CanPlay(Array.Empty<string>()), Is.True);
            Assert.That(progress.HasCompletedAllPrerequisites(Array.Empty<string>()), Is.True);
            Assert.Throws<ArgumentNullException>(() => progress.HasCompletedAllPrerequisites(null));
            Assert.That(progress.CanPlayLesson("dfs", Array.Empty<string>()), Is.False);
            Assert.Throws<ArgumentNullException>(() => progress.CanPlay(null));
        }

        [Test]
        public void ServerUpdatesKeepMissingLevelsButClearExplicitEmptyLevels()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            int changes = 0;
            progress.Changed += () => changes++;
            progress.ApplyServerCompletions(new[] { "bubble" }, new[] { 0, 1, 3, 4 });
            Assert.That(store.Data.linkedConstructionStages, Is.EqualTo(5));
            Assert.That(store.Data.bubbleLevels, Is.EqualTo(4));
            progress.ApplyServerCompletions(new[] { "bubble" });
            Assert.That(changes, Is.EqualTo(1));
            progress.ApplyServerCompletions(new[] { "bubble" }, Array.Empty<int>(),
                bubbleDifficulties: new[] { "easy", "unknown" });
            Assert.That(store.Data.linkedConstructionStages, Is.Zero);
            Assert.That(store.Data.bubbleLevels, Is.EqualTo(1));
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]> { ["queue-mixed"] = new[] { "medium" } });
            progress.ApplyServerMixedLevels(null);
            Assert.That(store.Data.mixedQueueLevels, Is.EqualTo(2));
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]>());
            Assert.That(store.Data.mixedQueueLevels, Is.Zero);
            Assert.That(changes, Is.EqualTo(4));
            Assert.That(store.Saves, Is.EqualTo(changes));
        }

        [Test]
        public void MapResponsesAreIdempotentAndNeverSaveToTheGuestSnapshot()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            int changes = 0;
            progress.Changed += () => changes++;
            var attempt = Guid.NewGuid();
            var lessons = new[] { "bubble", "selection" };
            var topics = new[] { "sort" };
            for (int i = 0; i < 2; i++)
            {
                progress.ApplyServerMapProgress(new[] { "bubble" }, lessons, topics);
                progress.ApplyServerMapUnlock(attempt, "selection", "sort");
                progress.ApplyServerMapDifficulties(new Dictionary<string, string[]> { ["bubble"] = new[] { "easy", "invalid" } });
                progress.ApplyServerCourseStages(new Dictionary<string, int> { ["tree-bfs"] = 2 });
            }
            progress.ApplyServerMapUnlock(attempt, "other", "other");
            progress.ApplyServerMapProgress(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>());
            Assert.That(progress.UnlockedLessonForAttempt(attempt), Is.EqualTo("selection"));
            Assert.That(progress.UnlockedTopicForAttempt(attempt), Is.EqualTo("sort"));
            Assert.That(progress.HasMapLessonAccess("selection"), Is.True);
            Assert.That(progress.HasVerifiedMapDifficulty("bubble", 0), Is.True);
            Assert.That(progress.ClearedMapCourseStages("tree-bfs"), Is.EqualTo(2));
            Assert.That(changes, Is.EqualTo(4));
            Assert.That(store.Saves, Is.Zero);
        }

        [Test]
        public void LessonRulesUseLastValidEntryAndDistinguishEmptyFromMissing()
        {
            var progress = new ProgressService(new Store());
            int changes = 0;
            progress.Changed += () => changes++;
            progress.ApplyLessonRules(null);
            Assert.That(progress.LessonPublished("quick"), Is.True);
            progress.ApplyLessonRules(Array.Empty<LessonRule>());
            Assert.That(progress.LessonPublished("quick"), Is.False);
            var rule = new LessonRule { Id = "quick", Published = true, StarThresholds = new[] { 1, 2, 3 } };
            progress.ApplyLessonRules(new[] { null, new LessonRule(), new LessonRule { Id = "quick" }, rule });
            progress.LessonStarThresholds("quick")[0] = 10;
            progress.ApplyLessonRules(new[] { rule });
            Assert.That(progress.LessonStarThresholds("quick"), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(progress.LessonPublished("quick"), Is.True);
            Assert.That(changes, Is.EqualTo(2));
        }

        [TestCase("bubble")]
        [TestCase("selection")]
        [TestCase("insertion")]
        [TestCase("merge")]
        [TestCase("quick")]
        public void SortOrderNotifiesOnceAfterTheEffectivePolicyChanges(string lesson)
        {
            var store = new Store();
            var progress = new ProgressService(store);
            var observed = new List<string>();
            progress.Changed += () => observed.Add(progress.LessonSortOrder(lesson));
            LessonRule Rule(string order) => new LessonRule { Id = lesson, Published = true, SortOrder = order };

            progress.ApplyLessonRules(new[] { Rule(null) });
            progress.ApplyLessonRules(new[] { Rule("random") });
            progress.ApplyLessonRules(new[] { Rule("ascending") });
            progress.ApplyLessonRules(new[] { Rule("descending") });
            progress.ApplyLessonRules(new[] { Rule("descending") });
            progress.ApplyLessonRules(new[] { Rule("ascending") });
            progress.ApplyLessonRules(new[] { Rule(null) });

            Assert.That(observed, Is.EqualTo(new[] { "random", "ascending", "descending", "ascending", "random" }));
            Assert.That(store.Saves, Is.Zero);
        }

        [Test]
        public void MultipleChangedSortPoliciesPublishOneCompleteRuleSet()
        {
            var progress = new ProgressService(new Store());
            LessonRule[] Rules(string first, string second) => new[]
            {
                new LessonRule { Id = "merge", SortOrder = first },
                new LessonRule { Id = "quick", SortOrder = second }
            };
            progress.ApplyLessonRules(Rules("ascending", "descending"));
            int changes = 0;
            progress.Changed += () =>
            {
                changes++;
                Assert.That(progress.LessonSortOrder("merge"), Is.EqualTo("descending"));
                Assert.That(progress.LessonSortOrder("quick"), Is.EqualTo("ascending"));
            };
            progress.ApplyLessonRules(Rules("descending", "ascending"));
            progress.ApplyLessonRules(Rules("descending", "ascending").Reverse().ToArray());
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void DifficultyLimitsNotifyOnlyWhenTheEffectiveOverrideChanges()
        {
            var progress = new ProgressService(new Store());
            int changes = 0;
            progress.Changed += () => changes++;
            void Apply(int limit) => progress.ApplyLessonRules(new[] { new LessonRule
            {
                Id = "queue-peek", Published = true, TimeLimit = 137,
                TimeLimitsByDifficulty = new Dictionary<string, int> { ["medium"] = limit }
            } });

            Apply(9);
            Apply(86401);
            Assert.That(changes, Is.EqualTo(1));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 1), Is.EqualTo(137));
            Apply(10);
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 1), Is.EqualTo(10));
            Apply(86400);
            Apply(86400);
            Assert.That(changes, Is.EqualTo(3));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 1), Is.EqualTo(86400));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 3), Is.EqualTo(137));
        }

        [Test]
        public void EveryPrerequisiteMustBeCompleted()
        {
            var progress = new ProgressService(new Store());
            progress.CompleteLesson("bubble");
            Assert.That(progress.CanPlay(new[] { "bubble", "selection" }), Is.False);
            Assert.That(progress.HasCompletedAllPrerequisites(new[] { "bubble", "selection" }), Is.False);
            progress.CompleteLesson("selection");
            Assert.That(progress.CanPlay(new[] { "bubble", "selection" }), Is.True);
            Assert.That(progress.HasCompletedAllPrerequisites(new[] { "bubble", "selection" }), Is.True);
        }

        [Test]
        public void GraphCurriculumRespectsPublicationAndServerPrerequisites()
        {
            var progress = new ProgressService(new Store());
            Assert.That(progress.CanPlayLesson("bfs", Array.Empty<string>()), Is.True);
            progress.ApplyLessonRules(new[]
            {
                new LessonRule { Id = "bfs", Published = true, Prerequisites = new[] { "graph-basics" } },
                new LessonRule { Id = "dfs", Published = false },
                new LessonRule { Id = "linear", Published = true }
            });
            Assert.That(progress.CanPlayLesson("bfs", Array.Empty<string>()), Is.False);
            progress.CompleteLesson("graph-basics");
            Assert.That(progress.CanPlayLesson("bfs", Array.Empty<string>()), Is.True);
            Assert.That(progress.LessonPublished("dfs"), Is.False);
            Assert.That(progress.LessonPublished("dijkstra"), Is.False);
            progress.ApplyLessonRules(null);
            Assert.That(progress.LessonPublished("dfs"), Is.False);
            Assert.That(progress.CanPlayLesson("linear", Array.Empty<string>()), Is.True);
        }

        [TestCase("bubble")]
        [TestCase("stack-push")]
        [TestCase("bst-search")]
        [TestCase("matrix-transpose")]
        public void CatalogRulesBlockAndReopenPreviouslyPlayableLessons(string id)
        {
            var progress = new ProgressService(new Store());
            progress.CompleteLesson(id);
            progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Published = false } });
            Assert.That(progress.CanPlayLesson(id, Array.Empty<string>()), Is.False);
            Assert.That(progress.IsCompleted(id), Is.True);
            progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Published = true } });
            Assert.That(progress.CanPlayLesson(id, Array.Empty<string>()), Is.True);
        }

        [Test]
        public void LessonConfigurationUsesDifficultyOverridesWithTheLessonLimitAsFallback()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyLessonRules(new[] { new LessonRule {
                Id = "queue-peek", Name = "Queue Lab", Difficulty = "Medium", Published = true, TimeLimit = 137,
                StarThresholds = new[] { 110, 220, 330 }, HintsAllowed = false,
                TimeLimitsByDifficulty = new Dictionary<string, int> { ["medium"] = 211, ["hard"] = 87 }
            } });
            Assert.That(progress.LessonName("queue-peek", "Queue"), Is.EqualTo("Queue Lab"));
            Assert.That(progress.LessonDifficulty("queue-peek", 0), Is.EqualTo(1));
            Assert.That(progress.LessonStartingDifficulty("queue-peek", 0), Is.Zero);
            Assert.That(progress.LessonStartingDifficulty("queue-peek", 1), Is.EqualTo(1));
            Assert.That(progress.LessonStartingDifficulty("queue-peek", 2), Is.EqualTo(2));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300), Is.EqualTo(137));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 0), Is.EqualTo(137));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 1), Is.EqualTo(211));
            Assert.That(progress.LessonTimeLimit("queue-peek", 300, 2), Is.EqualTo(87));
            Assert.That(progress.LessonStarThresholds("queue-peek"), Is.EqualTo(new[] { 110, 220, 330 }));
            Assert.That(progress.LessonHintsAllowed("queue-peek"), Is.False);
        }

        [Test]
        public void SelectionStartsAndContinuesFromTheConfiguredMinimum()
        {
            var progress = new ProgressService(new Store());
            var rule = new LessonRule { Id = "selection", Published = true, Difficulty = "Hard" };
            progress.ApplyLessonRules(new[] { rule });
            Assert.That(progress.LessonStartingDifficulty("selection", progress.NextSelectionLevel), Is.EqualTo(2));
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, "selection", 2), Is.False);
            progress.ApplyServerCompletions(new[] { "selection" });
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, "selection", 2), Is.True);
            Assert.That(ChallengeProgression.NextDifficulty(progress, "selection", 2, false), Is.Null);
            Assert.That(progress.IsSelectionLevelCompleted(0), Is.False);

            progress.ApplyLessonRules(new[] { new LessonRule { Id = "selection", Published = true, Difficulty = "Easy" } });
            Assert.That(progress.LessonStartingDifficulty("selection", progress.NextSelectionLevel), Is.Zero);
            Assert.That(progress.IsSelectionLevelCompleted(2), Is.True);

            progress = new ProgressService(new Store());
            rule.Difficulty = "Medium";
            progress.ApplyLessonRules(new[] { rule });
            Assert.That(progress.LessonStartingDifficulty("selection", progress.NextSelectionLevel), Is.EqualTo(1));
            progress.CompleteSelectionLevel(1, guest: false);
            Assert.That(progress.LessonStartingDifficulty("selection", progress.NextSelectionLevel), Is.EqualTo(2));
            Assert.That(ChallengeProgression.NextDifficulty(progress, "selection", 1, false), Is.EqualTo(2));
        }

        [Test]
        public void DifficultyLocksSurviveReloadsAndOpenConfiguredLowerLevels()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            Assert.That(progress.CanSelectDifficulty("selection", 0), Is.True);
            Assert.That(progress.CanSelectDifficulty("selection", 1), Is.False);
            Assert.That(progress.CanSelectDifficulty("selection", 2), Is.False);
            progress.CompleteSelectionLevel(0, guest: true);
            progress = new ProgressService(store);
            Assert.That(progress.CanSelectDifficulty("selection", 1), Is.True);
            Assert.That(progress.CanSelectDifficulty("selection", 2), Is.False);
            progress.CompleteSelectionLevel(1, guest: true);
            progress.CompleteSelectionLevel(2, guest: true);
            progress = new ProgressService(store);
            for (int i = 0; i < 3; i++) Assert.That(progress.CanSelectDifficulty("selection", i), Is.True);

            var fresh = new ProgressService(new Store());
            fresh.ApplyLessonRules(new[] { new LessonRule { Id = "selection", Published = true, Difficulty = "Medium" } });
            Assert.That(fresh.CanSelectDifficulty("selection", 0), Is.True);
            Assert.That(fresh.CanSelectDifficulty("selection", 1), Is.True);
            Assert.That(fresh.CanSelectDifficulty("selection", 2), Is.False);
            fresh.CompleteSelectionLevel(1, guest: true);
            Assert.That(fresh.CanSelectDifficulty("selection", 2), Is.True);
        }

        [TestCase("tree-basics")]
        [TestCase("tree-dfs")]
        [TestCase("tree-bfs")]
        [TestCase("bst-search")]
        [TestCase("bst-insert")]
        [TestCase("bst-delete")]
        [TestCase("matrix")]
        [TestCase("matrix-transpose")]
        [TestCase("matrix-spiral")]
        [TestCase("matrix-bfs")]
        [TestCase("matrix-dfs")]
        public void MapCourseChoicesFollowVerifiedStagesAndPreserveFinalCompletions(string id)
        {
            var progress = new ProgressService(new Store());
            Assert.That(progress.OffersDifficultyChoice(id), Is.False);
            for (int cleared = 0; cleared <= 2; cleared++)
            {
                progress.ApplyServerCourseStages(new Dictionary<string, int> { [id] = cleared });
                Assert.That(progress.OffersDifficultyChoice(id), Is.True);
                for (int level = 0; level < 3; level++)
                    Assert.That(progress.CanSelectDifficulty(id, level), Is.EqualTo(level <= cleared));
            }
            progress.CompleteLesson(id);
            progress.ApplyServerCourseStages(new Dictionary<string, int> { [id] = 0 });
            Assert.That(progress.CanSelectDifficulty(id, 2), Is.True);
            Assert.That(progress.CanSelectDifficulty(id, 3), Is.False);
        }

        [Test]
        public void LinkedListChoicesFollowTheRecordedStages()
        {
            foreach (string id in new[] { "linked-list", LinkedTraversal.LessonId, LinkedTraversal.SearchLessonId,
                LinkedInsertion.LessonId, LinkedInsertion.DeletionLessonId, LinkedReversal.LessonId })
            {
                var progress = new ProgressService(new Store());
                Assert.That(progress.MapDifficultyCount(id), Is.EqualTo(3), id);
                for (int stage = 1; stage <= 3; stage++)
                {
                    Assert.That(progress.CanSelectDifficulty(id, stage - 1), Is.True, id);
                    Assert.That(progress.IsDifficultyCleared(id, stage - 1), Is.False, id);
                    Assert.That(progress.CanSelectDifficulty(id, stage), Is.False, id);
                    progress.CompleteGuestLinkedStage(id, stage);
                    Assert.That(progress.IsDifficultyCleared(id, stage - 1), Is.True, id);
                }
            }
        }

        [TestCase("stack-push")]
        [TestCase("stack-pop")]
        [TestCase("stack-peek")]
        [TestCase("queue-enqueue")]
        [TestCase("queue-dequeue")]
        [TestCase("queue-peek")]
        public void SingleStageChoicesOfferOnlyEasy(string id)
        {
            var progress = new ProgressService(new Store());
            Assert.That(ChallengeProgression.ForLesson(id), Is.EqualTo(ChallengeProgression.Kind.SingleStage));
            Assert.That(progress.MapDifficultyCount(id), Is.EqualTo(1));
            Assert.That(progress.CanSelectDifficulty(id, 0), Is.True);
            Assert.That(progress.IsDifficultyCleared(id, 0), Is.False);
            progress.ApplyServerCompletions(new[] { id });
            Assert.That(progress.IsDifficultyCleared(id, 0), Is.True);
            Assert.That(progress.CanSelectDifficulty(id, 1), Is.False);
            Assert.That(progress.CanSelectDifficulty(id, 2), Is.False);
        }

        [Test]
        public void GuestNameIsValidatedAndTrimmed()
        {
            var progress = new ProgressService(new Store());
            Assert.Throws<ArgumentException>(() => progress.SetGuestName(" "));
            progress.SetGuestName("  Nhà thám hiểm  ");
            Assert.That(progress.GuestName, Is.EqualTo("Nhà thám hiểm"));
        }

        [Test]
        public void BubbleEasyUnlocksTheNextLessonAndDifficultyMarksStayIndependent()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            Assert.That(progress.NextBubbleLevel, Is.Zero);
            progress.CompleteBubbleLevel(0);
            Assert.That(new ProgressService(store).NextBubbleLevel, Is.EqualTo(1));
            Assert.That(progress.IsCompleted("bubble"), Is.True);
            Assert.That(progress.IsBubbleLevelCompleted(1), Is.False);
            Assert.That(progress.IsBubbleLevelCompleted(2), Is.False);
            progress.CompleteBubbleLevel(2);
            Assert.That(progress.IsBubbleLevelCompleted(1), Is.False);
            progress.CompleteBubbleLevel(2);
            Assert.That(new ProgressService(store).CompletedCount, Is.EqualTo(1));
        }

        [TestCase("bubble"), TestCase("selection"), TestCase("insertion"), TestCase("merge"), TestCase("quick")]
        [TestCase("linear"), TestCase("binary"), TestCase("stack-mixed"), TestCase("queue-mixed")]
        [TestCase("graph-basics"), TestCase("bfs"), TestCase("dfs"), TestCase("dijkstra")]
        public void FreshDeviceCanSelectMediumWhenTheServerConfirmsMapEasy(string lesson)
        {
            var progress = new ProgressService(new Store());
            Assert.That(progress.CanSelectDifficulty(lesson, 1), Is.False);
            progress.ApplyServerMapProgress(new[] { lesson }, new[] { lesson }, Array.Empty<string>());
            Assert.That(progress.CanSelectDifficulty(lesson, 1), Is.True);
            Assert.That(progress.CanSelectDifficulty(lesson, 2), Is.False);
            Assert.That(progress.IsCompleted(lesson), Is.False);
        }

        [Test]
        public void MapEasyAccessSurvivesAStaleReplyWithoutCompletingTheNextLesson()
        {
            var progress = new ProgressService(new Store());
            string[] previous = { "bubble", "selection", "insertion" };
            string[] open = { "bubble", "selection", "insertion", "merge" };
            progress.ApplyServerMapProgress(previous, open, Array.Empty<string>());
            var receipt = Guid.NewGuid();
            progress.ApplyServerMapProgress(new[] { "bubble", "selection", "insertion", "merge" },
                new[] { "bubble", "selection", "insertion", "merge", "quick" }, Array.Empty<string>());
            progress.ApplyServerMapUnlock(receipt, "quick", null);
            progress.ApplyServerMapProgress(previous, open, Array.Empty<string>());
            Assert.That(progress.HasPassedMapEasy("merge") && progress.HasMapLessonAccess("quick"), Is.True);
            Assert.That(progress.HasPassedMapEasy("quick") || progress.IsCompleted("quick") || progress.HasEarnedTopicAccess("linked"), Is.False);
            Assert.That(progress.IsQuickLevelCompleted(0) || progress.IsQuickLevelCompleted(1) || progress.IsQuickLevelCompleted(2), Is.False);
        }

        [Test]
        public void SuggestedDifficultyFindsMissingLevelsEvenAfterARecordedHardWin()
        {
            var store = new Store { Data = new ProgressSnapshot { selectionLevels = 6, bubbleLevels = 7 } };
            var progress = new ProgressService(store);
            progress.ApplyServerCompletions(new[] { "selection", "stack-mixed" }, bubbleDifficulties: new[] { "easy", "medium", "hard" });
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]> { ["stack-mixed"] = new[] { "easy", "hard" } });

            progress = new ProgressService(store);
            Assert.That(progress.FirstUnclearedDifficulty("selection", except: 2), Is.Zero);
            Assert.That(progress.FirstUnclearedDifficulty("stack-mixed"), Is.EqualTo(1));
            Assert.That(progress.FirstUnclearedDifficulty("bubble"), Is.Null);
            progress.CompleteSelectionLevel(0, guest: false);
            Assert.That(progress.FirstUnclearedDifficulty("selection"), Is.Null);
        }

        [TestCase("Easy", null, false, 0)]
        [TestCase("Medium", null, false, 1)]
        [TestCase("Medium", "medium", true, null)]
        [TestCase("Hard", null, true, null)]
        public void MixedProgressionUsesDifficultiesTheServerOffers(string minimum, string extraWin, bool canAdvance, int? next)
        {
            const string lesson = "stack-mixed";
            var progress = new ProgressService(new Store());
            progress.ApplyLessonRules(new[] { new LessonRule { Id = lesson, Published = true, Difficulty = minimum } });
            progress.ApplyServerCompletions(new[] { lesson });
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]>
            {
                [lesson] = extraWin == null ? new[] { "hard" } : new[] { "hard", extraWin }
            });
            Assert.That(ChallengeProgression.CanOpenNextLesson(progress, lesson, 2), Is.EqualTo(canAdvance));
            Assert.That(ChallengeProgression.NextDifficulty(progress, lesson, 2, canContinueStage: false), Is.EqualTo(next));
        }

        [TestCase("Easy", 0)]
        [TestCase("Medium", 1)]
        [TestCase("Hard", 2)]
        public void InitialDifficultyOpensLowerLevelsWithoutCompletingThem(string configured, int maximum)
        {
            foreach (string id in new[] { "bubble", "selection", "insertion", "merge", "quick", "linear", "binary",
                "stack-mixed", "queue-mixed", "graph-basics", "bfs", "dfs", "dijkstra" })
            {
                var store = new Store();
                for (int refresh = 0; refresh < 2; refresh++)
                {
                    var progress = new ProgressService(store);
                    progress.ApplyLessonRules(new[] { new LessonRule { Id = id, Published = true, Difficulty = configured } });
                    for (int level = 0; level < 3; level++)
                    {
                        Assert.That(progress.CanSelectDifficulty(id, level), Is.EqualTo(level <= maximum), id);
                        Assert.That(progress.IsMapRoundCleared(id, level), Is.False, id);
                    }
                    Assert.That(progress.IsCompleted(id), Is.False, id);
                }
            }
        }

        [Test]
        public void ServerBubbleEasyUnlockDoesNotAwardHard()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyServerCompletions(new[] { "bubble" }, bubbleDifficulties: new[] { "easy" });
            Assert.That(progress.IsCompleted("bubble"), Is.True);
            Assert.That(progress.IsBubbleLevelCompleted(0), Is.True);
            Assert.That(progress.IsBubbleLevelCompleted(1), Is.False);
            Assert.That(progress.IsBubbleLevelCompleted(2), Is.False);
        }

        [Test]
        public void MixedProofsResumeFromConfiguredMinimumAndPreserveCompletedReplay()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]>
            {
                ["stack-mixed"] = new[] { "medium" },
                ["queue-mixed"] = new[] { "easy", "medium" },
            });
            progress = new ProgressService(store);
            progress.ApplyServerMixedLevels(null);
            Assert.That(progress.NextMixedCollectionLevel("stack-mixed", 0), Is.Zero);
            Assert.That(progress.NextMixedCollectionLevel("stack-mixed", 1), Is.EqualTo(2));
            Assert.That(progress.NextMixedCollectionLevel("queue-mixed", 0), Is.EqualTo(2));
            Assert.That(progress.IsCompleted("queue-mixed"), Is.False);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Enqueue), Is.Zero);
            progress.ApplyServerCompletions(new[] { "queue-mixed" });
            Assert.That(progress.NextMixedCollectionLevel("queue-mixed", 1), Is.EqualTo(1));
        }

        [Test]
        public void DirectHardWinKeepsTheMissingMediumLevelInMixedProgress()
        {
            var progress = new ProgressService(new Store());
            progress.ApplyServerCompletions(new[] { "stack-mixed" });
            progress.ApplyServerMixedLevels(new Dictionary<string, string[]> { ["stack-mixed"] = new[] { "easy", "hard" } });
            Assert.That(progress.IsMixedCollectionLevelCompleted("stack-mixed", 1), Is.False);
            Assert.That(progress.NextMixedCollectionLevel("stack-mixed", 0), Is.EqualTo(1));
        }

        [Test]
        public void StackDifficultiesPersistIndependentlyAndOnlyHardCompletesALesson()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.CompleteCollectionLevel(CollectionOperation.Push, 0, true);
            progress.CompleteCollectionLevel(CollectionOperation.Push, 1, true);
            progress = new ProgressService(store);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Push), Is.EqualTo(2));
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Pop), Is.Zero);
            Assert.That(progress.CompletedCount, Is.Zero);
            progress.CompleteCollectionLevel(CollectionOperation.Push, 2, true);
            progress.CompleteCollectionLevel(CollectionOperation.Push, 2, true);
            Assert.That(new ProgressService(store).CompletedCount, Is.EqualTo(1));
            Assert.That(progress.GuestProfile.PracticeDays.Count, Is.EqualTo(1));
        }

        [Test]
        public void ServerStackWinsPreserveLocalDifficulties()
        {
            var progress = new ProgressService(new Store());
            progress.CompleteCollectionLevel(CollectionOperation.Peek, 0, false);
            Assert.Throws<InvalidOperationException>(() => progress.CompleteCollectionLevel(CollectionOperation.Peek, 2, false));
            progress.ApplyServerCompletions(new[] { "stack-peek" });
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Peek, 0), Is.True);
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Peek, 2), Is.True);
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Pop, 2), Is.False);
        }

        [Test]
        public void QueueDifficultiesPersistWithoutTouchingOtherQueueOrStackLessons()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.CompleteCollectionLevel(CollectionOperation.Push, 0, true);
            progress.CompleteCollectionLevel(CollectionOperation.Enqueue, 0, true);
            progress.CompleteCollectionLevel(CollectionOperation.Enqueue, 1, true);
            progress = new ProgressService(store);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Enqueue), Is.EqualTo(2));
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Dequeue), Is.Zero);
            Assert.That(progress.NextCollectionLevel(CollectionOperation.Push), Is.EqualTo(1));
            Assert.That(progress.CompletedCount, Is.Zero);
            Assert.Throws<InvalidOperationException>(() => progress.CompleteCollectionLevel(CollectionOperation.Enqueue, 2, false));
            progress.ApplyServerCompletions(new[] { "queue-enqueue" });
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Enqueue, 2), Is.True);
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Enqueue, 1), Is.True);
            Assert.That(progress.IsCollectionLevelCompleted(CollectionOperation.Push, 2), Is.False);
        }

        [Test]
        public void GraphPracticeIsIndependentAndTheLastLevelUsesLessonCompletion()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            progress.CompleteGraphPractice(GraphLessonKind.Bfs, 0);
            progress.CompleteGraphPractice(GraphLessonKind.Bfs, 1);
            progress = new ProgressService(store);
            Assert.That(progress.NextGraphLevel(GraphLessonKind.Bfs), Is.EqualTo(2));
            Assert.That(progress.NextGraphLevel(GraphLessonKind.Dfs), Is.Zero);
            Assert.That(progress.IsCompleted("bfs"), Is.False);
            progress.ApplyServerCompletions(new[] { "graph-basics", "bfs" });
            Assert.That(progress.IsGraphLevelCompleted(GraphLessonKind.Bfs, 1), Is.True);
            Assert.That(progress.IsGraphLevelCompleted(GraphLessonKind.Bfs, 2), Is.True);
            Assert.That(progress.IsGraphLevelCompleted(GraphLessonKind.Dfs, 2), Is.False);
        }

        [Test]
        public void GraphBasicsResumesTheNewStagesWithoutRequiringLegacyPlayersToReplayTheFirst()
        {
            var store = new Store();
            var progress = new ProgressService(store);
            var basics = GraphLessonKind.Basics;
            Assert.That(progress.NextGraphLevel(basics), Is.Zero);
            progress.CompleteGraphPractice(basics, 0);
            Assert.That(progress.NextGraphLevel(basics), Is.EqualTo(1));
            Assert.That(progress.IsCompleted("graph-basics"), Is.False);
            store = new Store();
            progress = new ProgressService(store);
            progress.ApplyServerCompletions(new[] { "graph-basics" });
            progress = new ProgressService(store);
            Assert.That(progress.IsGraphLevelCompleted(basics, 0), Is.True);
            Assert.That(progress.IsGraphLevelCompleted(basics, 2), Is.False);
            Assert.That(progress.NextGraphLevel(basics), Is.EqualTo(1));
            progress.CompleteGraphPractice(basics, 1);
            Assert.That(progress.NextGraphLevel(basics), Is.EqualTo(2));
            progress.CompleteGraphPractice(basics, 2);
            progress = new ProgressService(store);
            Assert.That(progress.IsGraphLevelCompleted(basics, 2), Is.True);
            Assert.That(progress.NextGraphLevel(GraphLessonKind.Bfs), Is.Zero);
        }
    }
}
