using System.Collections;
using System.Linq;
using NUnit.Framework;
using Offroad.Garage;
using Offroad.Player;
using Offroad.Salvage;
using Offroad.Tools;
using Offroad.Town;
using Offroad.UI;
using Offroad.Vehicle;
using Offroad.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Offroad.Tests
{
    /// <summary>
    /// The town and its first job, the way a player does it: the townsfolk are at their places, Doreen gives the job,
    /// a come-along from the wagon's tow hook to the post on the bank cranks it out of the creek, and she pays.
    /// </summary>
    public class CreekPullTest
    {
        InputReader input;
        Camera cam;
        Transform me;

        [UnityEngine.TestTools.UnityTest, Timeout(600000)]
        public IEnumerator TakeTheJobPullTheWagonGetPaid()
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
                // ---- the town and its people ----
                Assert.That(TownFolk.Instance, Is.Not.Null);
                foreach (var p in TownFolk.Folk)
                {
                    Assert.That(p.body, Is.Not.Null, p.name + " is in town");
                    float off = p.body.position.y - ScrapPiles.HeightAt(p.body.position);
                    Debug.Log($"[Town] {p.name} ({p.job}) at {p.body.position}, {off:0.00} m off the ground");
                    Assert.That(Mathf.Abs(off), Is.LessThan(0.6f), p.name + " stands on the ground");
                }
                Assert.That(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name.ToLowerInvariant().Contains("town hall")), Is.True, "the town hall is built");
                yield return Shot(new Vector3(700f, 0f, 505f), new Vector3(700f, 0f, 548f), 6f, "town_north");
                yield return Shot(new Vector3(726f, 0f, 494f), new Vector3(731.2f, 0f, 484.7f), 1.8f, "town_diner_doreen");
                yield return Shot(new Vector3(700f, 0f, 520f), new Vector3(718f, 0f, 546f), 2.5f, "town_hardware_hollis");

                // ---- the job ----
                Assert.That(CreekPull.Taken, Is.False);
                Debug.Log("[Job] Doreen: " + CreekPull.TalkToDoreen());
                Assert.That(CreekPull.Taken, Is.True, "talking to Doreen takes the job");
                Debug.Log("[Job] Ray: " + CreekPull.TalkToRay());
                Debug.Log("[Job] board: " + CreekPull.BoardText());
                var wagon = CreekPull.Wagon;
                Assert.That(wagon, Is.Not.Null, "the wagon is in the creek");
                var buried = wagon.GetComponent<BuriedScrap>();
                Assert.That(wagon.Stuck, Is.True);
                Assert.That(CreekPull.Out, Is.False);
                Vector3 start = wagon.transform.position;
                Debug.Log($"[Job] wagon at {start}, centre ground {ScrapPiles.HeightAt(wagon.Centre):0.00} (water {SandboxLayout.WaterSurface}), needs {buried.Breakout / 1000f:0.0} kN");
                yield return Shot(new Vector3(705f, 0f, 199f), wagon.Centre, 3f, "creek_wagon_stuck");

                // Can't be pulled out by hand.
                float cash = Wallet.Cash;
                Assert.That(CreekPull.TalkToDoreen(), Does.Not.Contain("Here's"), "no pay while it's still in");
                Assert.That(Wallet.Cash, Is.EqualTo(cash));

                // ---- the come-along: tow hook to the post ----
                Hotbar.Give(Tool.ComeAlong, quiet: true);
                Hotbar.Instance.Pick(Tool.ComeAlong);
                Vector3 hook = wagon.transform.TransformPoint(new Vector3(0f, 0.42f, -2.5f));
                Vector3 post = new Vector3(CreekPull.PostAt.x, 0f, CreekPull.PostAt.y); post.y = ScrapPiles.HeightAt(post);
                yield return LookAndPress(hook + (hook - wagon.Centre).normalized * 0.4f, hook);
                Debug.Log("[Job] hook: " + Notice.Text);
                yield return LookAndPress(post, post + Vector3.up * 1f);
                var strap = ComeAlong.Mine;
                Assert.That(strap, Is.Not.Null, "the strap is on: " + Notice.Text);
                Debug.Log($"[Job] strap: pulled kind {strap.Pulled.kind}, anchor kind {strap.Anchor.kind}, {strap.Winch.Length:0.0} m");
                Assert.That(strap.Anchor.kind, Is.EqualTo(2), "the post holds");
                yield return Shot(post + new Vector3(-5f, 0f, 2f), Vector3.Lerp(post, wagon.Centre, 0.5f), 3f, "creek_strap_on");

                Vector3 side = Vector3.Lerp(hook, post, 0.6f) + Vector3.left * 1.5f; side.y = ScrapPiles.HeightAt(side) + 0.1f;
                VehicleSwitcher.Instance.player.Teleport(side, 0f);
                float best = 0f;
                input.ScriptPrimary = true;
                for (float t = 0f; t < 40f && !CreekPull.Out; t += Time.fixedDeltaTime) { best = Mathf.Max(best, strap.Winch.Tension); yield return new WaitForFixedUpdate(); }
                input.ScriptPrimary = false;
                Debug.Log($"[Job] after cranking: stuck {wagon.Stuck}, out {CreekPull.Out}, moved {Vector3.Distance(start, wagon.transform.position):0.0} m, centre ground {ScrapPiles.HeightAt(wagon.Centre):0.00}, best {best / 1000f:0.0} kN, strap {strap.Winch.Length:0.0} m");
                Assert.That(wagon.Stuck, Is.False, "cranking breaks it free of the creek bed");
                Assert.That(CreekPull.Out, Is.True, "and drags it up onto dry ground");
                yield return Fixed(2f);
                yield return Shot(post + new Vector3(-6f, 0f, 3f), wagon.Centre, 3f, "creek_wagon_out");
                input.ScriptSecondary = true; yield return null; yield return null; input.ScriptSecondary = false;

                // ---- paid ----
                string said = CreekPull.TalkToDoreen();
                Debug.Log("[Job] Doreen: " + said);
                Assert.That(CreekPull.Paid, Is.True);
                Assert.That(Wallet.Cash - cash, Is.EqualTo(CreekPull.Pay).Within(0.01f), "she pays for it out");
                CreekPull.TalkToDoreen();
                Assert.That(Wallet.Cash - cash, Is.EqualTo(CreekPull.Pay).Within(0.01f), "and only once");

                // Taken to the diner lot: the extra.
                Vector3 lot = new Vector3(CreekPull.DinerLot.center.x, 0f, CreekPull.DinerLot.center.y); lot.y = ScrapPiles.HeightAt(lot) + 0.6f;
                wagon.Settle(lot, Quaternion.Euler(0f, 90f, 0f));
                yield return Fixed(1.5f);
                Assert.That(CreekPull.AtDiner, Is.True);
                Debug.Log("[Job] Doreen: " + CreekPull.TalkToDoreen());
                Assert.That(Wallet.Cash - cash, Is.EqualTo(CreekPull.Pay + CreekPull.Bonus).Within(0.01f), "the extra for bringing it home");
                Assert.That(CreekPull.Saved, Is.EqualTo(7));
                Assert.That(wagon.Keep, Is.True, "the scrap man won't take it");
            }
            finally { input.ScriptPrimary = false; input.ScriptSecondary = false; input.Scripted = false; VehicleSwitcher.ScratchStart = false; VehicleSwitcher.AutoSetup = false; }
        }

        IEnumerator Shot(Vector3 from, Vector3 at, float eye, string name)
        {
            from.y = ScrapPiles.HeightAt(from) + eye;
            if (at.y == 0f) at.y = ScrapPiles.HeightAt(at) + 1.2f;
            cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation(at - from));
            yield return ScrapBuildShot.Take(cam, name);
        }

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
