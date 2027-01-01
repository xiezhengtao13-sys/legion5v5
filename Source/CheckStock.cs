// Build this console test alongside Runtime/SkillStock.cs, outside the Unity player.
using System;
class CheckStock {
    static void Expect(bool ok){if(!ok)throw new Exception("Skill stock invariant failed");}
    static void Main(){
        var s=new SkillStock();
        s.Reset(0);
        s.Resize(0,2,10,10,0);
        Expect(s.count==2 && s.Spend(2,10,10) && s.Spend(2,10.22f,10));
        for(int i=0;i<1000;i++)Expect(!s.Spend(2,11,10) && s.count==0);
        s.Refresh(2,19.99f,10);Expect(s.count==0);
        s.Refresh(2,20,10);Expect(s.count==1);
        s.Resize(2,3,20,8,0);Expect(s.count==2);
        s.Refresh(3,30,8);Expect(s.count==3 && s.next==0);
        for(int i=0;i<3;i++)Expect(s.Spend(3,31+i,8));
        Expect(!s.Spend(3,34,8));
        s.Refresh(3,100,8);Expect(s.count==3);
        s.Resize(0,2,110,10,115);Expect(s.count==1 && s.next==115);
        s.Refresh(2,115,10);Expect(s.count==2);
        s.count=-1;s.next=0;s.Refresh(2,120,10);Expect(s.count==0 && !s.Spend(2,120,10));
        Console.WriteLine("Passed: charge unlock, 1000 empty attempts, recovery, rank increase, active cooldown and corrupt state");
    }
}
