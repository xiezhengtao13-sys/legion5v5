using System;
using System.Collections.Generic;

// One match registry. Configurations are shared; identity and lifetime belong to units.
public sealed class CombatWorld
{
    readonly HashSet<CombatUnit> units=new HashSet<CombatUnit>();
    int nextId;
    // The registry is pruned by OnDisable / OnDestroy. Retain hash-set order for
    // tied targets and expose a struct enumerator to hot loops.
    public IEnumerable<CombatUnit> Units => units;
    public HashSet<CombatUnit>.Enumerator GetEnumerator()=>units.GetEnumerator();
    public int Count { get { return units.Count; } }
    public event Action<CombatUnit,CombatUnit> Died;
    public event Action<CombatUnit> Revived;
    public void Register(CombatUnit unit) { if(units.Add(unit)) unit.instanceId=++nextId; }
    public void Remove(CombatUnit unit) { units.Remove(unit); }
    public bool Contains(CombatUnit unit) { return unit!=null && units.Contains(unit); }
    public void Clear() { units.Clear(); }
    public void NotifyDeath(CombatUnit victim,CombatUnit source) { if(Died!=null) Died(victim,source); }
    public void NotifyRevive(CombatUnit unit) { if(Revived!=null) Revived(unit); }
}
