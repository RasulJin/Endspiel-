using System.Collections;
using System.Linq;
using Jam.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Jam.PlayTests
{
    // Tests for the final review's findings (each failed before its fix).
    public class ReviewFixPlayTests
    {
        Table table;

        [SetUp]
        public void SetUp() => table = TableBootstrap.Build(TableBootstrap.LoadLevel("level1"));

        [TearDown]
        public void TearDown() => Object.Destroy(table.Root.gameObject);

        [UnityTest]
        public IEnumerator Click_ThroughRockFill_DoesNothing()
        {
            yield return null;
            // the oracle is the drawn geometry itself: colliders on every solid mass (rock and the fog of war); wherever the
            // first thing under the pointer is such a mass, no floor cell behind it may answer
            foreach (var r in table.Root.GetComponentsInChildren<MeshRenderer>())
            {
                string n = r.gameObject.name, root = r.transform.parent == table.Level.transform ? n : r.transform.parent.name;
                if (n == "Unseen" || root == "MassWall" || n == "MassWall") r.gameObject.AddComponent<MeshCollider>();
            }
            Physics.SyncTransforms();
            int tried = 0, masses = 0, wrong = 0;
            Cell sample = default;
            var cam = table.Camera;
            foreach (var zoom in new[] { 1f, 2.2f })   // the party's view and a pulled-back one
            {
                cam.transform.position = table.Level.transform.position + (cam.transform.position - table.Level.transform.position) * (zoom == 1f ? 1f : 1.6f);
                for (float u = 0.02f; u < 1f; u += 0.02f)
                for (float v = 0.02f; v < 1f; v += 0.02f)
                {
                    var ray = cam.ViewportPointToRay(new Vector3(u, v, 0f));
                    tried++;
                    if (!Physics.Raycast(ray, out var hit, 200f)) continue;
                    var core = hit.collider.bounds;   // a graze within 5 cm of a mass's edge may go either way
                    core.Expand(-0.1f);
                    if (!core.IntersectRay(ray)) continue;
                    masses++;
                    if (!table.Level.TryCell(ray, out var c)) continue;
                    float landing = (table.Level.ToWorld(c).y - ray.origin.y) / ray.direction.y;   // where the ray meets that floor
                    if (landing > hit.distance + 0.2f) { wrong++; sample = c; }
                }
            }
            Assert.Greater(masses, 200, "no masses in view");
            Assert.AreEqual(0, wrong, $"of {masses} pointer rays on a mass, {wrong} answered with a floor cell behind it (e.g. {sample})");
        }

        [UnityTest]
        public IEnumerator Pointer_OverEndTurnButton_DoesNotReachTheBoard()
        {
            yield return null;
            Canvas.ForceUpdateCanvases();
            var rt = (RectTransform)table.Hud.EndTurn.transform;
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            var centre = (corners[0] + corners[2]) / 2f;   // overlay canvas: world corners are screen pixels
            Assert.IsTrue(table.Input.PointerOverUi(centre));
            Assert.IsFalse(table.Input.HandlePointer(centre));
        }

        [UnityTest]
        public IEnumerator Enemy_HopsFacingWhereItGoes()
        {
            var enemy = table.Match.Units.First(u => u.Team == Team.Master);
            var fig = table.Figures[enemy];
            var rest = ArtLibrary.Load().Get("Thief").transform.rotation;
            var to = fig.transform.position + new Vector3(0f, 0f, -1f);   // a step toward the player
            yield return fig.GetComponent<Figurine>().HopTo(to, 0.05f);
            var facing = fig.transform.rotation * Quaternion.Inverse(rest) * Vector3.forward;
            Assert.Greater(Vector3.Dot(facing, Vector3.back), 0.9f, $"facing {facing}");
        }

        [UnityTest]
        public IEnumerator FigurePick_NearestVisible()
        {
            yield return null;
            var warrior = table.Match.Units.First(u => u.Id == "warrior");
            var thief = table.Match.Units.First(u => u.Id == "thief");
            var cam = table.Camera;
            Vector2 Screen(Unit u) => cam.WorldToScreenPoint(table.Figures[u].transform.position + Vector3.up * 0.6f);
            // a point a little toward the thief from midway: the thief is nearer, though the warrior comes first in the list
            var p = Vector2.Lerp(Screen(warrior), Screen(thief), 0.7f);
            Assert.AreSame(thief, table.Input.FigureAt(p, 200f));
            // an enemy in an unopened zone is never picked
            var hidden = table.Match.Units.First(u => u.Team == Team.Master);   // level 1 sees the hall over the balcony's edge
            table.Level.Revealed.Remove(hidden.Cell);
            Assert.IsNull(table.Input.FigureAt(cam.WorldToScreenPoint(table.Figures[hidden].transform.position + Vector3.up * 0.6f), 30f));
        }
    }
}
