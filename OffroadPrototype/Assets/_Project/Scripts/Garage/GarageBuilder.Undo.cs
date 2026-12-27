using System.Collections.Generic;
using Offroad.UI;
using Offroad.Vehicle.Parts;
using UnityEngine;

namespace Offroad.Garage
{
    /// <summary>
    /// Undo and redo, with no limit while the vehicle is on the lift: every part fitted or taken off can be
    /// stepped back and forward (Ctrl+Z / Ctrl+Y, or the d-pad left and right). Each step remembers the
    /// whole build, the bin and how far each part is bolted, so going back is always exact.
    /// </summary>
    public partial class GarageBuilder
    {
        class Step
        {
            public string what;
            public Blueprint bp;
            public Dictionary<string, List<float>> bin;
            public Dictionary<string, float> bolts;
            public Dictionary<MatKind, float> stock;
        }

        readonly List<Step> undoSteps = new List<Step>();
        readonly List<Step> redoSteps = new List<Step>();
        const int MaxSteps = 300;

        public int UndoCount => undoSteps.Count;
        public int RedoCount => redoSteps.Count;

        Step Snapshot(string what) => new Step
        {
            what = what,
            bp = bp.Copy(),
            bin = PartsBin.Snapshot(),
            bolts = new Dictionary<string, float>(bolts),
            stock = MaterialStock.Snapshot(),
        };

        /// <summary>Call just before a change: remembers how things were, and forgets anything you'd undone.</summary>
        void Remember(string what, string tightKey = null)
        {
            var s = Snapshot(what);
            if (tightKey != null) s.bolts.Remove(tightKey);   // a part taken off comes back bolted, as it was
            undoSteps.Add(s);
            if (undoSteps.Count > MaxSteps) undoSteps.RemoveAt(0);
            redoSteps.Clear();
        }

        void ForgetSteps()
        {
            undoSteps.Clear();
            redoSteps.Clear();
        }

        public bool Undo()
        {
            if (onLift == null) return false;
            if (undoSteps.Count == 0) { Notice.Show("Nothing to undo"); return false; }
            var s = undoSteps[undoSteps.Count - 1];
            undoSteps.RemoveAt(undoSteps.Count - 1);
            redoSteps.Add(Snapshot(s.what));
            return Restore(s, "Undone: " + s.what);
        }

        public bool Redo()
        {
            if (onLift == null) return false;
            if (redoSteps.Count == 0) { Notice.Show("Nothing to redo"); return false; }
            var s = redoSteps[redoSteps.Count - 1];
            redoSteps.RemoveAt(redoSteps.Count - 1);
            undoSteps.Add(Snapshot(s.what));
            return Restore(s, "Redone: " + s.what);
        }

        bool Restore(Step s, string say)
        {
            workingKey = null;
            picked = null; dragging = null; selPart = null; selSlot = null;
            if (DrawMode)
            {
                // A drawn build goes back the same way any change is made, through the rules' door, so in co-op the host
                // puts it back for everybody. The bin and the rack only change once it has.
                var t = onLift;
                bool answered = false, made = false;
                Offroad.Building.LiveBuild.Ask(t, new Offroad.Building.BuildOp { kind = Offroad.Building.BuildOp.Kind.Whole, board = true, whole = s.bp.ToJson() }, (ok, why, _) =>
                {
                    answered = true; made = ok;
                    if (!ok) { Notice.Show(why); return; }
                    PartsBin.Restore(s.bin);
                    if (s.stock != null) MaterialStock.Restore(s.stock);
                    if (t != null && onLift == t) Reload();
                    Notice.Show(say);
                });
                if (t != null) Offroad.Audio.Sfx.At("clink", t.transform.position + Vector3.up, 0.35f, 1.1f, 3f);
                return !answered || made;
            }
            bp = s.bp.Copy();
            PartsBin.Restore(s.bin);
            if (s.stock != null) MaterialStock.Restore(s.stock);
            bolts.Clear();
            foreach (var kv in s.bolts) bolts[kv.Key] = kv.Value;
            bool ok = Apply(say);
            Offroad.Audio.Sfx.At("clink", onLift.transform.position + Vector3.up, 0.35f, 1.1f, 3f);
            return ok;
        }

        /// <summary>Ctrl+Z / Ctrl+Y (and Ctrl+Shift+Z) in the garage.</summary>
        bool UndoKeys(Event e)
        {
            if (e.type != EventType.KeyDown || Typing || !(e.control || e.command)) return false;
            if (e.keyCode == KeyCode.Z && !e.shift) { Undo(); e.Use(); return true; }
            if (e.keyCode == KeyCode.Y || (e.keyCode == KeyCode.Z && e.shift)) { Redo(); e.Use(); return true; }
            return false;
        }
    }
}
