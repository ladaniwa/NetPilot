namespace NetPilot;

// Only transitions observed within one continuous sampling run can establish an outage.
internal sealed class LinkJournal
{
    private sealed class State(string name, bool up, string addresses)
    {
        public string Name = name;
        public bool Up = up;
        public string Addresses = addresses;
        public TimeSpan? DownSince;
        public readonly Dictionary<string, Reach> Targets = new();
    }

    readonly Dictionary<string, State> states = new();

    public List<LinkEvent> Record(DateTimeOffset now, TimeSpan clock, IReadOnlyList<Adapter> adapters, bool gap)
    {
        var events = new List<LinkEvent>();
        if (gap)
        {
            foreach (var (id, old) in states)
                events.Add(new(now, id, old.Name, Reach.Unverified) { Kind = EventKind.Gap });
            states.Clear();
        }

        var present = new HashSet<string>();
        foreach (var a in adapters)
        {
            present.Add(a.Id);
            if (!states.TryGetValue(a.Id, out var state))
                states[a.Id] = state = new State(a.Name, a.IsUp, a.Addresses);
            state.Name = a.Name;
            if (state.Up && !a.IsUp) Down(a.Id, state);
            else if (!state.Up && a.IsUp)
            {
                events.Add(new(now, a.Id, a.Name, a.Status)
                {
                    Kind = EventKind.LinkUp,
                    Outage = state.DownSince.HasValue ? clock - state.DownSince.Value : null
                });
                state.Up = true;
                state.DownSince = null;
            }
            else if (a.IsUp && state.Addresses != a.Addresses)
            {
                events.Add(new(now, a.Id, a.Name, a.Status) { Kind = EventKind.AddressChanged });
                state.Targets.Clear();
            }
            state.Addresses = a.Addresses;
            if (!a.IsUp) continue;

            foreach (var key in state.Targets.Keys.ToArray())
                if (key != ProbeTargets.Primary && key != a.Secondary?.Target) state.Targets.Remove(key);

            if (a.PrimaryTime == now) Track(ProbeTargets.Primary, a.Status);
            if (a.Secondary is { } other && other.Time == now) Track(other.Target, other.Status);
            void Track(string target, Reach status)
            {
                bool observed = state.Targets.TryGetValue(target, out var before);
                if (observed ? status != before : status is Reach.NoRoute or Reach.Timeout)
                    events.Add(new(now, a.Id, a.Name, status) { Kind = EventKind.TargetChanged, Target = target });
                state.Targets[target] = status;
            }
        }
        foreach (var (id, state) in states)
            if (state.Up && !present.Contains(id)) Down(id, state);
        return events;

        void Down(string id, State state)
        {
            state.Up = false;
            state.Targets.Clear();
            state.DownSince = clock;
            events.Add(new(now, id, state.Name, Reach.Down) { Kind = EventKind.LinkDown });
        }
    }
}
