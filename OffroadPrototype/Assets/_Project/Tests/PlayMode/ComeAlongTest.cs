using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Terrain;
using Offroad.Tools;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.Wilderness;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Offroad.Tests
{
    /// <summary>
    /// The come-along, on foot from the scratch start: hook a half-buried piece, hook a tree or stump, crank, and the
    /// piece comes out of the ground and towards the anchor. Right click takes it off. Done with the hands, as a player.
    /// </summary>
    public class ComeAlongTest
    {
        InputReader input;
        Camera cam;
        Transform me;

        [UnityEngine.TestTools.UnityTest, Timeout(600000)]
        public IEnumerator CrankABuriedPieceOutOfTheGround()
        {
            DevMenu.LoadSavedOnStart = false;
            VehicleSwitcher.AutoSetup = true; VehicleSwitcher.ScratchStart = true;
            yield return SceneManager.LoadSceneAsync("Valley");
            yield return null; yield return null;
            cam = Camera.main;
            if (cam.TryGetComponent<ChaseCamera>(out var chase)) chase.enabled = false;
            input = InputReader.Instance; input.Scripted = true;
            me = VehicleSwitcher.Instance.player.transform;
            try
            {
                yield return Fixed(1f);
                Hotbar.Give(Tool.ComeAlong, quiet: true);
                Hotbar.Instance.Pick(Tool.ComeAlong);
                Assert.That(Hotbar.Instance.Current, Is.EqualTo(Tool.ComeAlong));

                // A half-buried piece with something solid 5 to 10 m from it.
                Vector3 home = me.position;
                WildThing tree = null; BuriedScrap buried = null;
                foreach (var b in LoosePart.All.Where(l => l != null && l.Stuck).OrderBy(l => Vector3.Distance(l.transform.position, home)).Select(l => l.GetComponent<BuriedScrap>()).Where(b => b != null).Take(40))
                {
                    var w = Wild.Instance;
                    for (int i = 0; w != null && w.Get(i) != null; i++)
                    {
                        var t = w.Get(i);
                        if (t.gone || !(t.kind == WildKind.Tree || (t.kind == WildKind.Rock && t.size >= 0.6f))) continue;
                        float d = Vector3.Distance(t.pos, b.transform.position);
                        if (d > 5f && d < 10f) { tree = t; break; }
                    }
                    if (tree != null) { buried = b; break; }
                }
                Assert.That(buried, Is.Not.Null, "a buried piece with a tree or boulder near it");
                var piece = buried.GetComponent<LoosePart>();
                Vector3 start = piece.transform.position;
                Debug.Log($"[ComeAlong] {piece.Spec?.name} {buried.Burial * 100f:0}% buried, needs {buried.Breakout / 1000f:0.0} kN; anchor {tree.Name} {Vector3.Distance(tree.pos, start):0.0} m away");

                // Hook the piece, then the tree.
                yield return LookAndPress(start, piece.Centre);
                StringAssert.StartsWith("Hooked on", Notice.Text);
                yield return LookAndPress(tree.pos, tree.pos + Vector3.up * (tree.kind == WildKind.Tree ? 1.1f : tree.size * 0.4f));
                var strap = ComeAlong.Mine;
                Assert.That(strap, Is.Not.Null, "the strap is on: " + Notice.Text);
                Assert.That(strap.Pulled.kind, Is.EqualTo(3), "the scrap is the end that moves");
                Assert.That(strap.Anchor.kind, Is.EqualTo(4), "the tree holds");
                yield return ScrapBuildShot.Take(cam, "come_along_hooked");

                // Stand by the strap and crank.
                Vector3 mid = Vector3.Lerp(start, tree.pos, 0.4f) + Vector3.Cross(tree.pos - start, Vector3.up).normalized * 1.2f;
                mid.y = ScrapPiles.HeightAt(mid) + 0.1f;
                VehicleSwitcher.Instance.player.Teleport(mid, 0f);
                float best = 0f, length0 = strap.Winch.Length;
                input.ScriptPrimary = true;
                for (float t = 0f; t < 25f && buried.Stuck; t += Time.fixedDeltaTime) { best = Mathf.Max(best, strap.Winch.Tension); yield return new WaitForFixedUpdate(); }
                Debug.Log($"[ComeAlong] first crank: strap {length0:0.0} -> {strap.Winch.Length:0.0} m, best {best / 1000f:0.0} kN of {buried.Breakout / 1000f:0.0}: {(buried.Stuck ? "still stuck" : "came free")}");
                if (buried.Stuck)
                {
                    input.ScriptPrimary = false;
                    // Dig round it with the shovel's stamp, as a player would, and crank again.
                    Vector3 bp = piece.transform.position;
                    for (int k = 0; k < 3; k++)
                        foreach (var off in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.zero })
                            DeformableTerrain.ApplyStampAll(new TerrainStamp { Kind = StampKind.Dig, Center = bp + off, Width = 1.3f, Amount = 0.2f, SoilLayer = -1 });
                    yield return Fixed(0.5f);
                    Debug.Log($"[ComeAlong] dug round it: now needs {buried.Breakout / 1000f:0.0} kN");
                    input.ScriptPrimary = true;
                    for (float t = 0f; t < 25f && buried.Stuck; t += Time.fixedDeltaTime) { best = Mathf.Max(best, strap.Winch.Tension); yield return new WaitForFixedUpdate(); }
                }
                Assert.That(buried.Stuck, Is.False, $"cranking pulls it out of the ground (best {best / 1000f:0.0} kN, needs {buried.Breakout / 1000f:0.0})");
                for (float t = 0f; t < 10f; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate();
                input.ScriptPrimary = false;
                float moved = Vector3.Distance(piece.transform.position, start);
                float nearer = Vector3.Distance(start, tree.pos) - Vector3.Distance(piece.transform.position, tree.pos);
                Debug.Log($"[ComeAlong] after cranking on: moved {moved:0.0} m, {nearer:0.0} m nearer the {tree.Name.ToLowerInvariant()}, strap {strap.Winch.Length:0.0} m, flew up to {piece.transform.position.y - ScrapPiles.HeightAt(piece.transform.position):0.0} m off the ground");
                Assert.That(nearer, Is.GreaterThan(0.8f), "once free it's dragged towards the tree");
                Assert.That(piece.transform.position.y - ScrapPiles.HeightAt(piece.transform.position), Is.LessThan(1.5f), "dragged, not flung");
                cam.transform.position = mid + Vector3.up * 2f - (tree.pos - start).normalized * 3f; cam.transform.LookAt(piece.Centre);
                yield return ScrapBuildShot.Take(cam, "come_along_pulled");

                // Right click takes it off.
                input.ScriptSecondary = true; yield return null; yield return null; input.ScriptSecondary = false;
                yield return null;
                Assert.That(ComeAlong.Mine, Is.Null, "right click unhooks it");
            }
            finally { input.ScriptPrimary = false; input.ScriptSecondary = false; input.Scripted = false; }
        }

        /// <summary>Walk up to it and look at the point, then press the button once.</summary>
        IEnumerator LookAndPress(Vector3 near, Vector3 at)
        {
            Vector3 d = me.position - near; d.y = 0f;
            Vector3 stand = near + (d.sqrMagnitude > 0.01f ? d.normalized : Vector3.back) * 2.2f;
            stand.y = ScrapPiles.HeightAt(stand) + 0.1f;
            VehicleSwitcher.Instance.player.Teleport(stand, 0f);
            yield return Fixed(0.3f);
            cam.transform.position = stand + Vector3.up * 1.6f;
            cam.transform.LookAt(at);
            yield return null; yield return null;
            input.ScriptPrimary = true; yield return null; yield return null;
            input.ScriptPrimary = false; yield return null; yield return null;
        }

        static IEnumerator Fixed(float s) { for (float t = 0f; t < s; t += Time.fixedDeltaTime) yield return new WaitForFixedUpdate(); }
    }
}
