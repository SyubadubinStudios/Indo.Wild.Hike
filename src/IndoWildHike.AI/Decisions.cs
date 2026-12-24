namespace IndoWildHike.AI;

public enum Status { Success, Failure, Running }

/// <summary>A behaviour tree in four small combinators. Leaves are plain functions over the owning agent.</summary>
public delegate Status Behavior<in T>(T context, float dt);

public static class Behave
{
    /// <summary>First child that does not fail.</summary>
    public static Behavior<T> Select<T>(params Behavior<T>[] children) => (context, dt) =>
    {
        foreach (var child in children)
            if (child(context, dt) is var status and not Status.Failure) return status;
        return Status.Failure;
    };

    /// <summary>Children in order until one does not succeed.</summary>
    public static Behavior<T> Sequence<T>(params Behavior<T>[] children) => (context, dt) =>
    {
        foreach (var child in children)
            if (child(context, dt) is var status and not Status.Success) return status;
        return Status.Success;
    };

    public static Behavior<T> When<T>(Func<T, bool> condition) => (context, _) => condition(context) ? Status.Success : Status.Failure;

    public static Behavior<T> Do<T>(Action<T, float> action) => (context, dt) =>
    {
        action(context, dt);
        return Status.Running;
    };
}

/// <summary>Score options and choose among the best few, so behaviour is sensible without being predictable.</summary>
public static class Utility
{
    public static T? Choose<T>(IEnumerable<T> options, Func<T, float> score, Core.Rng rng, float spread = 0.75f) where T : class
    {
        var scored = options.Select(o => (Option: o, Score: score(o))).Where(s => s.Score > 0).OrderByDescending(s => s.Score).ToList();
        if (scored.Count == 0) return null;
        var near = scored.TakeWhile(s => s.Score >= scored[0].Score * spread).ToList();
        var roll = rng.Next() * near.Sum(s => s.Score);
        foreach (var (option, value) in near)
            if ((roll -= value) <= 0) return option;
        return near[^1].Option;
    }
}

/// <summary>One thing an agent can do in a plan: what must hold first, and what holds afterwards.</summary>
public sealed record PlanAction(string Name, int Requires, int Provides, float Cost);

/// <summary>Goal-oriented planning over up to 32 boolean facts. Camp chores are few, so uniform-cost search is instant.</summary>
public static class Planner
{
    public static List<PlanAction>? Plan(int state, int goal, IReadOnlyList<PlanAction> actions)
    {
        var open = new PriorityQueue<int, float>();
        var best = new Dictionary<int, (float Cost, int From, PlanAction? Via)> { [state] = (0, state, null) };
        open.Enqueue(state, 0);
        while (open.TryDequeue(out var current, out _))
        {
            if ((current & goal) == goal)
            {
                var plan = new List<PlanAction>();
                while (best[current] is { Via: { } via } step)
                {
                    plan.Add(via);
                    current = step.From;
                }
                plan.Reverse();
                return plan;
            }
            foreach (var action in actions)
            {
                if ((current & action.Requires) != action.Requires) continue;
                var next = current | action.Provides;
                var cost = best[current].Cost + action.Cost;
                if (best.TryGetValue(next, out var known) && known.Cost <= cost) continue;
                best[next] = (cost, current, action);
                open.Enqueue(next, cost);
            }
        }
        return null;
    }
}
