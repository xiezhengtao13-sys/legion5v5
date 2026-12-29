using System;
using System.Collections.Generic;
using System.Linq;

// One match registry. Configurations are shared; identity and lifetime belong to units.
public sealed class CombatWorld
{
    readonly HashSet<CombatUnit> units=new HashSet<CombatUnit>();
    int nextId;
    public IEnumerable<CombatUnit> Units { get { return units.Where(u=>u!=null); } }
    public int Count { get { return Units.Count(); } }
    public event Action<CombatUnit,CombatUnit> Died;
    public event Action<CombatUnit> Revived;
    public void Register(CombatUnit unit) { if(units.Add(unit)) unit.instanceId=++nextId; }
    public void Remove(CombatUnit unit) { units.Remove(unit); }
    public bool Contains(CombatUnit unit) { return unit!=null && units.Contains(unit); }
    public void Clear() { units.Clear(); }
    public void NotifyDeath(CombatUnit victim,CombatUnit source) { if(Died!=null) Died(victim,source); }
    public void NotifyRevive(CombatUnit unit) { if(Revived!=null) Revived(unit); }
}
