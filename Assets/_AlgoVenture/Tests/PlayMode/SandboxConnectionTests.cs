using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AlgoVenture.Core;
using AlgoVenture.Features.Learning;
using AlgoVenture.Features.WorldMap;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

namespace AlgoVenture.Tests
{
    public sealed class SandboxConnectionTests
    {
        [UnityTest]
        public IEnumerator LinksFollowMovingNodesAfterResize([Values("linked-traversal", "tree-bfs", "dijkstra")] string id)
        {
            var host = new GameObject("Sandbox QA", typeof(RectTransform), typeof(Canvas));
            try
            {
                var font = TMP_Settings.defaultFontAsset;
                var board = new SandboxBoard(host.transform, font, font);
                var info = SandboxModel.Info(id);
                var frame = SandboxModel.Create(id, SandboxModel.DefaultInputs()[info.InputKey])
                    .First(f => f.Edges.Length > 0);
                board.Root.sizeDelta = new Vector2(880, 580);
                board.Render(frame, info, 0, 100, false, false, 1);
                var connections = host.GetComponentInChildren<SandboxConnections>();
                Assert.That(connections.enabled, Is.False);
                var initial = Endpoints(board.Root, frame);
                board.Root.sizeDelta = new Vector2(360, 400);
                board.Render(frame, info, 0, 100, true, true, 2);
                var moving = host.GetComponentsInChildren<SandboxMotion>();
                Assert.That(moving.Any(node => node.IsMoving), Is.True);
                Assert.That(connections.enabled, Is.True);
                var deadline = Time.realtimeSinceStartup + 5;
                while (moving.Any(node => node.IsMoving) && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(moving.Any(node => node.IsMoving), Is.False);
                yield return null; // The final connection update runs in LateUpdate.
                Assert.That(connections.enabled, Is.False);
                var settled = Endpoints(board.Root, frame);
                Assert.That(settled, Is.Not.EqualTo(initial));
                board.Render(frame, info, 0, 100, true, false, 2);
                var staticPoints = Endpoints(board.Root, frame);
                for (int i = 0; i < settled.Length; i++)
                    Assert.That(Vector2.Distance(settled[i], staticPoints[i]), Is.LessThan(.01f), $"{id} endpoint {i}");

                // Let even a one-frame move redraw the connections before their update goes idle.
                board.Root.sizeDelta = new Vector2(880, 580);
                board.Render(frame, info, 0, 100, false, true, 1000000);
                yield return null;
                yield return null;
                Assert.That(connections.enabled, Is.False);
                var returned = Endpoints(board.Root, frame);
                for (int i = 0; i < returned.Length; i++)
                    Assert.That(Vector2.Distance(returned[i], initial[i]), Is.LessThan(.01f), $"{id} reset endpoint {i}");
            }
            finally { Object.Destroy(host); }
        }

        private static Vector2[] Endpoints(Transform root, SandboxFrame frame)
        {
            if (frame.Kind == "linked")
            {
                var cable = root.GetComponentInChildren<LinkedConstructionWire>();
                var paths = (List<(Vector2[] Points, bool Highlight, bool Arrow)>)LessonMember.Get(cable, "_paths");
                Assert.That(paths.Count, Is.EqualTo(frame.Edges.Length));
                return paths.SelectMany(p => new[] { p.Points[0], p.Points[^1] }).ToArray();
            }
            var links = root.GetComponentsInChildren<GraphLinkGraphic>();
            Assert.That(links.Length, Is.EqualTo(frame.Edges.Length));
            return links.SelectMany(link => new[] { link.PointAt(0), link.PointAt(1) }).ToArray();
        }
    }
}
