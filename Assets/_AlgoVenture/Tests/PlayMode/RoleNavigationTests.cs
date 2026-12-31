using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using AlgoVenture.Core;
using AlgoVenture.Features.WorldMap;
using AlgoVenture.Infrastructure.Authentication;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AlgoVenture.Tests
{
    public sealed class RoleNavigationTests
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

        [TestCase("LEARNER", true)]
        [TestCase("INSTRUCTOR", true)]
        [TestCase("ADMIN", false)]
        [TestCase(null, false)]
        public void HeaderShowsClassesForLearnersAndPreviewForInstructors(string role, bool classroomVisible)
        {
            var host = new GameObject("Role navigation test");
            var catalog = ScriptableObject.CreateInstance<CurriculumCatalog>();
            try
            {
                var account = new GameAccountService("http://127.0.0.1:18081", Path.GetTempPath());
                if (role != null)
                    account.Sessions.Replace(new AuthSession(Guid.NewGuid().ToString(), "Player", "test-token", role: role));
                var progress = new ProgressService(new MemoryProgress());
                var services = new ApplicationServices(progress, new Navigation(), account, new Audio());
                var flow = host.AddComponent<WorldMapFlow>();
                var classroom = Button(host, "Classroom");
                var classroomLabel = new GameObject("Classroom label", typeof(RectTransform), typeof(TextMeshProUGUI));
                classroomLabel.transform.SetParent(classroom.transform, false);
                var leaderboard = Button(host, "Leaderboard");
                var sandbox = Button(host, "Sandbox");
                var notifications = Button(host, "Notifications");
                Set(flow, "_services", services);
                Set(flow, "catalog", catalog);
                Set(flow, "_initialProgress", progress);
                Set(flow, "_classroomAction", classroom);
                Set(flow, "_leaderboardAction", leaderboard);
                Set(flow, "_sandboxAction", sandbox);
                Set(flow, "_notificationAction", notifications);
                var actions = (List<Button>)typeof(WorldMapFlow).GetField("_accountActions", Fields).GetValue(flow);
                actions.Add(classroom);
                actions.Add(leaderboard);
                typeof(WorldMapFlow).GetMethod("RefreshAccountHeader", Fields).Invoke(flow, null);
                Assert.That(classroom.gameObject.activeSelf, Is.EqualTo(classroomVisible));
                if (classroomVisible)
                    Assert.That(classroomLabel.GetComponent<TextMeshProUGUI>().text,
                        Is.EqualTo("Lớp học"));
                Assert.That(account.CanJoinClassrooms, Is.EqualTo(role == "LEARNER"));
                Assert.That(account.CanPreviewAssignments, Is.EqualTo(role == "INSTRUCTOR"));
                Assert.That(leaderboard.gameObject.activeSelf, Is.EqualTo(role != null));
                Assert.That(sandbox.gameObject.activeSelf, Is.EqualTo(role != null));
                Assert.That(notifications.gameObject.activeSelf, Is.EqualTo(classroomVisible));
                Assert.That(new MapNotificationLoader(() => 0f).RefreshDue(services), Is.EqualTo(classroomVisible));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(catalog);
            }
        }

        private static void Set(WorldMapFlow flow, string name, object value) =>
            typeof(WorldMapFlow).GetField(name, Fields).SetValue(flow, value);

        private static Button Button(GameObject host, string name)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Button));
            child.transform.SetParent(host.transform);
            return child.GetComponent<Button>();
        }

        private sealed class MemoryProgress : IProgressStore
        {
            public ProgressSnapshot Load() => new ProgressSnapshot();
            public void Save(ProgressSnapshot snapshot) { }
        }

        private sealed class Navigation : ISceneNavigator
        {
            public bool IsLoading => false;
            public Task NavigateAsync(AppScene scene) => Task.CompletedTask;
        }

        private sealed class Audio : IAudioService
        {
            public bool Enabled { get; set; }
            public float Volume { get; set; }
            public void PlayTap() { }
            public void Play(AudioCue cue) { }
        }
    }
}
