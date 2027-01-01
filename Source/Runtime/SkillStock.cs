using System;

// Absolute times make one clock work for both players and bots, even across long frames.
internal struct SkillStock {
    internal int count;
    internal float next;
    float period;
    internal void Reset(int limit){
        count=Math.Max(0,limit);next=period=0;
    }
    internal void Resize(int before,int limit,float now,float cooldown,float ready){
        if(limit<=0){Reset(0);return;}
        if(before<=0){
            // A single-use skill may still be recharging when it gains a second charge.
            Reset(limit);
            if(ready>now){count--;next=ready;period=Math.Max(.05f,cooldown);}
        }else count=Math.Min(limit,Math.Max(0,count)+Math.Max(0,limit-before));
        Refresh(limit,now,cooldown);
    }
    internal void Refresh(int limit,float now,float cooldown){
        if(limit<=0)return;
        count=Math.Max(0,Math.Min(limit,count));
        if(count==limit){next=0;return;}
        if(next<=0 || period<=0){
            period=Math.Max(.05f,cooldown);next=now+period;
        }
        while(now>=next && count<limit){
            count++;next=count<limit ? next+period : 0;
        }
    }
    internal bool Spend(int limit,float now,float cooldown){
        if(limit<=0)return true;
        Refresh(limit,now,cooldown);
        if(count<=0)return false;
        if(count==limit){period=Math.Max(.05f,cooldown);next=now+period;}
        count--;return true;
    }
}
