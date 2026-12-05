using System;
using System.Collections.Generic;
using UnityEngine;

namespace Jam
{
    // The jam's secret words, stamped on the screen the first time each one happens in a run: the jury sees them at work.
    public static class SecretWords
    {
        public static event Action<string> Stamped;
        static readonly HashSet<string> shown = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { shown.Clear(); Stamped = null; }

        public static void NewRun() => shown.Clear();

        public static void Stamp(string word) { if (shown.Add(word)) Stamped?.Invoke(word); }
    }
}
