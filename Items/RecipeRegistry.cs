using System.Text.Json;
using static CubePlanet.DefinitionFile;

namespace CubePlanet;

/// <summary>
/// recipe_definitions.txt: {"recipes": [{"type": "smelting", "id_name": "...", "input": {namespace, id_name}, "output": {namespace, id_name, count},
/// "time": seconds}]}; "count" in the input: how many go in at once (1), so that whole things come out (5 sand: 3 glass). "type": "crafting": made by hand (<see cref="CraftRecipe"/>).
/// </summary>
public sealed class RecipeRegistry
{
    public sealed class Smelting { public string IdName; public int Input, Output; public int Take, Count; public double Time; /// <summary>As the machines have theirs.</summary>
        public ProcRecipe Batch; }
    public readonly List<Smelting> SmeltingRecipes = new();
    readonly Dictionary<int, Smelting> byInput = new();
    public readonly List<CraftRecipe> Crafts = new();

    public RecipeRegistry(IEnumerable<JsonElement> defs, ItemRegistry items, string file)
    {
        foreach (var e in defs)
        {
            string type = Str(e, "type"), name = Str(e, "id_name", "?");
            if (type == "crafting") { Crafts.Add(CraftRecipe.Parse(e, items, $"{file}: recipe '{name}'")); continue; }
            if (type != "smelting") throw new InvalidDataException($"{file}: recipe '{name}' has unknown type '{type}' (smelting, crafting)");
            int Item(string key)
            {
                var o = Get(e, key) ?? throw new InvalidDataException($"{file}: recipe '{name}' has no {key}");
                string n = Str(o, "namespace", "base") + ":" + Str(o, "id_name");
                return items.Has(n) ? items.Id(n) : throw new InvalidDataException($"{file}: recipe '{name}': unknown item '{n}'");
            }
            var r = new Smelting { IdName = name, Input = Item("input"), Output = Item("output"), Take = Processing.Whole(Num(e, "input.count", 1), $"{file}: recipe '{name}'"), Count = Processing.Whole(Num(e, "output.count", 1), $"{file}: recipe '{name}'"), Time = Num(e, "time", 10) }; r.Batch = new ProcRecipe { In = new[] { (r.Input, r.Take) }, Out = new[] { (r.Output, r.Count) }, Time = r.Time };
            if (!byInput.TryAdd(r.Input, r)) throw new InvalidDataException($"{file}: two smelting recipes use the same input ({name})");
            SmeltingRecipes.Add(r);
        }
    }
    /// <summary>For a furnace's window (<see cref="Processing.Tell"/>).</summary>
    public string Tell(BlockEntity e) => Processing.Tell(e.Inv("input"), e.Inv("output"), e.Inv("input")?[0] is { IsEmpty: false } s && SmeltingFor(s.Item) is { } r ? new[] { r.Batch } : Array.Empty<ProcRecipe>());
    public Smelting SmeltingFor(int item) => byInput.TryGetValue(item, out var r) ? r : null;
}
