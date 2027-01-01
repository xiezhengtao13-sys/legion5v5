using UnityEngine;
using System.Linq;

public sealed partial class LegionMatch {
    static readonly Color ink=new Color(.025f,.066f,.105f,.94f),line=new Color(.17f,.31f,.37f,.91f);
    static readonly Color gold=new Color(1,.83f,.49f),mint=new Color(.39f,.94f,.8f),soft=new Color(.69f,.8f,.88f);
    static readonly Color blue=new Color(.37f,.8f,1),red=new Color(1,.48f,.43f);
    static void Fill(Rect r,Color color) {
        var prev=GUI.color;GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=prev;
    }
    static void Box(Rect r,Color edge) {
        Fill(r,edge);Fill(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),ink);
    }
    static readonly System.Collections.Generic.Dictionary<int,GUIStyle> textStyles=new System.Collections.Generic.Dictionary<int,GUIStyle>();
    static void Text(Rect r,string text,int size,Color c,TextAnchor align=TextAnchor.MiddleCenter) {
        int key=size*16+(int)align;
        if(!textStyles.TryGetValue(key,out var style)) {
            style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=align,wordWrap=false,clipping=TextClipping.Clip};
            textStyles[key]=style;
        }
        style.normal.textColor=c;
        GUI.Label(r,text,style);
    }
    static bool Press(Rect r,string caption,Color c,string hint="") {
        bool hover=r.Contains(Event.current.mousePosition);
        Box(r,hover ? Color.white : c);
        if(hover)Fill(r,new Color(.3f,.65f,.74f,.15f));
        Text(r,caption,15,c);
        return GUI.Button(r,new GUIContent("",hint),GUIStyle.none);
    }
    static void Bar(Rect r,float ratio,Color color) {
        Fill(r,new Color(.12f,.2f,.27f));r.width*=Mathf.Clamp01(ratio);Fill(r,color);
    }
    int Choices(float left,float width,int selected,string[] names) {
        for(int i=0;i<names.Length;i++) {
            float x=left+i*width;
            if(Press(new Rect(x,540,width-4,34),names[i],i==selected ? mint : soft))selected=i;
            if(i==selected)Fill(new Rect(x+1,570,width-6,3),mint);
        }
        return selected;
    }
    void Options() {
        Box(new Rect(618,535,477,45),line);
        Text(new Rect(624,539,80,34),"敌方难度",15,soft);
        difficulty=Choices(706,66,difficulty,tiers);
        developer=Choices(914,89,developer ? 1 : 0,new[]{"玩家","开发者"})==1;
    }
    public bool HudHit(Vector2 p) {
        if(game.progression.ShopOpen || new Rect(14,142,300,65).Contains(p) || game.progression.HasPlan && new Rect(14,210,300,73).Contains(p))return true;
#if UNITY_WEBGL
        if(WebPilot.Touch)return p.y<70 || p.x<320 && p.y<140 || p.x>1018 && p.y<310 ||
            p.y>580 || p.y>385 && p.x<330 || p.x>915 && p.y>328 || board && new Rect(335,144,640,410).Contains(p);
#endif
        return new Rect(14,68,300,70).Contains(p) || p.y<=72 && (p.x<310 || p.x>1000 || p.x>437 && p.x<843)
            || p.y>590 && p.x<320 || !game.selection.rig.Overview && p.y>560 && p.x>=331 && p.x<970 || p.y>390 && p.x>982
            || board && new Rect(335,144,640,410).Contains(p);
    }
    string Spot() {
        if(game.Sight==null)return "练习";
        var u=game.Player;
        if(!u.Alive)return "复活 "+Mathf.CeilToInt(u.respawnAt-Time.time);
        if(u.Invisible)return game.Sight.Detected(1,u.transform.position) ? "被侦测" : "隐身中";
        if(game.Sight.Revealed(u))return "已暴露";
        return game.Sight.Brush(u.transform.position)==0 ? Role : "草丛中";
    }
    void TravelControls(HeroActor a) {
        bool flash=a.TravelAim==1,tp=a.TravelAim==2;
        if(Press(new Rect(14,146,146,56),flash ? "取消闪现" : a.FlashCD>0 ? "闪现 "+Mathf.CeilToInt(a.FlashCD)+"s" : "D  闪现",flash ? gold : a.FlashCD>0 ? soft : mint))a.AimTravel(1);
        if(Press(new Rect(166,146,148,56),tp ? "取消传送" : a.TeleportCD>0 ? "传送 "+Mathf.CeilToInt(a.TeleportCD)+"s" : "F  传送",tp ? gold : a.TeleportCD>0 ? soft : blue))a.AimTravel(2);
        var msg=a.TravelText;
        if(msg.Length==0)return;
        Box(new Rect(396,146,488,56),gold);
        Text(new Rect(400,148,480,44),msg,19,gold);
        if(a.Travelling)Bar(new Rect(405,191,470,6),a.Progress,mint);
    }
    static string ShortName(string name){int n=name.IndexOf('/');return n<0 ? name : name.Substring(0,n);}
    SkillAimPreview guide;
    internal void PlayerHud() {
        var u=game.Player;var a=u.actor;var p=a.Progression;var s=a.Skills;
        if(!a || !p || !s || game.structures.MatchEnded || game.progression.ShopOpen)return;
        int sec=(int)Age;
        Box(new Rect(14,14,275,48),line);
        Text(new Rect(22,18,101,38),a.Loadout.heroName,19,Color.white);
        Text(new Rect(123,18,55,38),"Lv."+p.Level,16,gold);
        Text(new Rect(177,18,104,38),Spot(),16,mint);
        Box(new Rect(447,12,386,54),line);
        Fill(new Rect(447,12,105,3),blue);Fill(new Rect(728,12,105,3),red);
        Text(new Rect(451,16,96,42),"蓝   "+kills[0],21,blue);
        Text(new Rect(734,16,96,42),kills[1]+"   红",21,red);
        Text(new Rect(550,12,180,31),(sec/60).ToString("00")+":"+(sec%60).ToString("00"),22,Color.white);
        Text(new Rect(550,41,180,22),Enabled ? tiers[difficulty]+"   ·   第 "+game.structures.Waves+" 波" : "自由练习",13,soft);
        TravelControls(a);
        game.progression.PlanHud(p);
        if(game.ShoppingTime){
            Box(new Rect(430,77,420,60),gold);
            Text(new Rect(434,78,412,30),"备战   "+Mathf.CeilToInt(game.BuySeconds)+" 秒后出发",20,gold);
            Text(new Rect(434,106,412,26),"Y 快购    ·    P 打开商店    ·    首波兵线同步出发",15,soft);
            Fill(new Rect(432,134,416*game.BuySeconds/10,3),mint);
        }
        if(Enabled && Press(new Rect(1010,14,119,41),"战绩  Tab",soft))Toggle();
        if(Press(new Rect(1139,14,127,41),"暂停  Esc",soft))game.Pause(true,"button");
#if UNITY_WEBGL
        if(WebPilot.Touch){
            Box(new Rect(340,597,570,114),line);
            if(Press(new Rect(348,605,132,47),p.Gold+" 金 · 商店",gold))game.progression.SetShop(true);
            if(Press(new Rect(348,656,132,47),a.Travelling ? "中断吟唱" : "回城 6s",soft)){
                if(a.Travelling)a.CancelTravel();else a.Recall();
            }
            Bar(new Rect(494,605,196,12),u.health/u.maxHealth,mint);
            Bar(new Rect(696,605,202,12),s.Mana/Mathf.Max(1,a.MaxMana),blue);
            Text(new Rect(494,619,196,25),"生命 "+(int)u.health+" / "+(int)u.maxHealth,16,mint);
            Text(new Rect(696,619,202,25),"资源 "+(int)s.Mana+" / "+(int)a.MaxMana,16,blue);
            for(int i=0;i<6;i++){
                Rect cell=new Rect(494+i*57,647,52,54);
                Box(cell,line);
                if(i>=p.Inventory.Count)continue;
                var item=game.progression.Data.FindItem(p.Inventory[i]);
                game.progression.DrawIcon(cell,item);
                float cd=p.RemainingItem(item.id);
                if(cd>0){Fill(cell,new Color(0,0,0,.65f));Text(cell,Mathf.CeilToInt(cd).ToString(),18,Color.white);}
                if(GUI.Button(cell,"",GUIStyle.none))p.UseItem(item.id);
            }
            Bar(new Rect(494,703,406,4),p.NextExperience>0 ? (float)p.Experience/p.NextExperience : 1,gold);
            if(Press(new Rect(838,647,62,54),"跟随",soft))game.selection.rig.SetOverview(false);
            return;
        }
#endif
        Box(new Rect(14,597,306,109),line);
        if(Press(new Rect(24,607,147,37),p.Gold+" 金   商店 P",gold))game.progression.SetShop(true);
        Text(new Rect(172,605,145,39),"补兵 "+playerCS+"   "+playerKills+" / "+a.Deaths,15,soft);
        for(int i=0;i<6;i++) {
            Rect cell=new Rect(24+i*48,654,41,41);
            Box(cell,line);
            if(i<p.Inventory.Count) {
                var item=game.progression.Data.FindItem(p.Inventory[i]);
                game.progression.DrawIcon(new Rect(cell.x+1,cell.y+1,39,39),item);
                float cd=p.RemainingItem(item.id);
                if(cd>0) {Fill(cell,new Color(0,0,0,.65f));Text(cell,Mathf.CeilToInt(cd).ToString(),15,gold);}
                GUI.Label(cell,new GUIContent("",item.name+"   "+item.Description));
            }
            Fill(new Rect(cell.x,cell.y,14,16),ink);
            Text(new Rect(cell.x,cell.y-1,14,17),(i+1).ToString(),11,soft);
        }
        if(game.selection.rig.Overview) {
            Box(new Rect(14,548,306,42),line);
            Text(new Rect(15,549,304,40),"M 返回战场    空格跟随英雄",15,mint);
            return;
        }
        Box(new Rect(331,597,638,109),line);
        Bar(new Rect(343,608,292,8),u.health/u.maxHealth,mint);
        Text(new Rect(343,618,292,19),"生命  "+(int)u.health+" / "+(int)u.maxHealth,13,mint);
        Bar(new Rect(645,608,218,8),s.Mana/Mathf.Max(1,a.MaxMana),blue);
        Text(new Rect(645,618,218,19),a.MaxMana>0 ? "资源  "+(int)s.Mana+" / "+(int)a.MaxMana : "无消耗",13,blue);
        if(Press(new Rect(873,605,84,31),a.Travelling ? "取消" : "B 回城",gold)){
            if(a.Travelling)a.CancelTravel();else a.Recall();
        }
        int suggest=SuggestedSkill(p);
        for(int i=0;i<3;i++) {
            float x=343+i*207;
            var skill=s.CurrentSkill(i);float cd=s.Remaining(i);
            string block=s.BlockReason(i);
            bool usable=cd<=0 && block.Length==0;
            bool canLevel=p.CanUpgrade(i);
            Rect cell=new Rect(x,637,canLevel ? 154 : 200,59);
            bool buffered=game.BufferedSkill==i || game.SecondSkill==i;
            var tone=buffered || s.ArmedSlot==i ? gold : usable ? mint : cd>0 ? new Color(1,.64f,.32f) : soft;
            Box(cell,tone);
            if(skill.icon)GUI.DrawTexture(new Rect(x+4,644,44,44),skill.icon,ScaleMode.ScaleToFit);
            if(!usable)Fill(new Rect(x+4,644,44,44),new Color(.01f,.03f,.07f,.66f));
            float textWidth=cell.width-50;
            string name=ShortName(skill.name);
            Text(new Rect(x+48,638,textWidth,27),"QWE"[i]+"  "+name,name.Length>5 && canLevel ? 13 : 16,Color.white);
            string note=buffered ? (game.BufferedSkill==i ? "连招 1" : "连招 2") : cd>0 ? "冷却 "+cd.ToString("0.0")+"s" : !usable ? block : s.ArmedSlot==i ? "瞄准中" : skill.charges>0 ? "可用 ×"+s.Charges(i) : "可用";
            if(skill.charges>0 && !buffered && usable && s.Charges(i)<skill.charges)
                note="可用 "+s.Charges(i)+"/"+skill.charges+" · "+s.NextCharge(i).ToString("0.0")+"s";
            else if(!buffered && !canLevel && usable && skill.cost>0)note+="  ·  "+skill.cost.ToString("0")+" 消耗";
            Text(new Rect(x+47,664,textWidth,28),note,16,tone);
            if(cd>0)Bar(new Rect(x+3,692,cell.width-6,3),1-cd/Mathf.Max(.1f,skill.cooldown*a.CooldownMultiplier),tone);
            Text(new Rect(x+2,674,46,20),"Lv."+p.Rank(i),13,Color.white);
            string tooltip=skill.name+"   ·   冷却 "+(skill.cooldown*a.CooldownMultiplier).ToString("0.#")+" 秒"+
                (skill.range>0 ? "   ·   距离 "+skill.range.ToString("0.#") : "")+(skill.cost>0 ? "   ·   消耗 "+skill.cost.ToString("0.#") : "")+
                "\n"+skill.description;
            if(GUI.Button(cell,new GUIContent("",tooltip),GUIStyle.none) && usable) {
                a.CancelTravel();game.Sight?.CancelEye();s.Arm(i);
            }
            if(canLevel){
                var up=new Rect(x+157,637,45,59);
                if(suggest==i){Fill(up,gold);Text(up,"推荐\n升级",15,ink);}
                else {Box(up,gold);Text(up,"升级",16,gold);}
                if(GUI.Button(up,new GUIContent("","升级 "+skill.name+" · Ctrl + "+"QWE"[i]),GUIStyle.none))p.Upgrade(i);
            }
        }
        Bar(new Rect(342,699,615,3),p.NextExperience>0 ? (float)p.Experience/p.NextExperience : 1,gold);
        string tip=GUI.tooltip;
        if(!string.IsNullOrEmpty(tip)) {
            Box(new Rect(331,462,638,128),line);
            GUI.Label(new Rect(344,466,612,119),tip,new GUIStyle(GUI.skin.label){fontSize=15,wordWrap=true,alignment=TextAnchor.MiddleLeft});
        } else {
            string hint=s.ArmedSlot>=0 ? s.Message : p.ActiveLabel();
            if(s.ArmedSlot>=0){
                if(!guide)guide=Object.FindObjectOfType<SkillAimPreview>();
                if(guide && guide.PreviewValid)hint=(guide.Resolved ? "锁定 "+guide.Resolved.label+"   " : "")+
                    (guide.Distance>0 ? guide.Distance.ToString("0.0")+" 米   " : "")+"左键施放   右键取消";
                else if(guide && !string.IsNullOrEmpty(guide.Reason))hint=guide.Reason+"   右键取消";
            }
            if(p.SkillPoints>0 && suggest<0 && s.ArmedSlot<0 && u.Alive && p.Level==2)hint="已保留技能点   ·   3 级可升级普通技能";
            if(suggest>=0 && s.ArmedSlot<0)hint="技能点 "+p.SkillPoints+"   ·   推荐升级 "+"QWE"[suggest]+"   "+ShortName(s.CurrentSkill(suggest).name)+"    按 U 加点";
            if(s.ArmedSlot<0 && !string.IsNullOrEmpty(game.Feedback))hint=game.Feedback;
            if(s.ArmedSlot<0 && game.BufferedSkill>=0)
                hint="连招队列   "+"QWE"[game.BufferedSkill]+(game.SecondSkill>=0 ? "  接  "+"QWE"[game.SecondSkill] : "")+game.ExitOrder+"    ·    S 取消";
            else if(s.ArmedSlot<0 && game.Striding && string.IsNullOrEmpty(game.Feedback))
                hint=(game.HeroStride ? "仅英雄 " : "走砍 ")+ShortName(game.StrideTarget)+"   ·   "+(u.WindingUp ? "攻击前摇" : u.nextAttackAt>Time.time ? "下次普攻 "+(u.nextAttackAt-Time.time).ToString("0.00")+" 秒" : "普攻就绪")+"   ·   松键停止";
            if(u.Alive && s.ArmedSlot<0 && (u.MovementLocked || Time.time<u.tauntUntil)){
                float end=Mathf.Max(Mathf.Max(u.rootUntil,u.tauntUntil),Mathf.Max(u.stunUntil,u.fearUntil));
                if(end>Time.time)hint=(u.stunUntil>Time.time ? "眩晕" : u.fearUntil>Time.time ? "恐惧" : u.tauntUntil>Time.time ? "嘲讽" : "定身")+"   ·   移动受限 "+(end-Time.time).ToString("0.0")+" 秒";
            }
            if(string.IsNullOrEmpty(hint)){
                if(!u.Alive)hint="等待复活   ·   P 查看出装   ·   按住 Tab 查看战绩";
                else if(game.selection.rig.Inspecting)hint="正在查看远处战场    ·    空格回到自己";
                else if(sec<25 && Enabled)hint=Role+"出发   ·   右键移动和攻击   ·   按住 A 走砍   ·   S 停止";
                else if(sec<65)hint="金色小兵可补刀   ·   按 C 补刀   ·   按住右键走位";
                else hint="Shift + 技能键 瞄准    B 回城    P 出装    按住 Tab 查看战绩";
            }
            Box(new Rect(331,563,638,29),line);
            Text(new Rect(334,564,632,27),hint,16,p.SkillPoints>0 ? gold : soft);
        }
    }
}

public sealed partial class LegionMatch {
    internal bool trace;
    internal void EyeHud() {
        var v=game.Sight;var a=game.Player.actor;var b=v.Bag(a);
        bool shop=game.progression.ShopOpen;
        int y=developer || shop ? 564 : 68;
        bool baseShop=game.progression.InShop(a.Unit);
        int goldLeft=a.Progression.Gold;
        Box(new Rect(14,y,300,70),line);
        if(Press(new Rect(21,y+6,99,32),"G  购眼 50",baseShop && goldLeft>=EyeData.Price ? gold : soft,"在己方泉水购买，最多携带 3 个"))v.Buy(a);
        if(!shop) {
            if(Press(new Rect(125,y+6,83,32),"Z  "+(v.armed ? "取消" : "眼 "+b.count),v.armed ? gold : b.count>0 ? mint : soft))v.AimEye();
            Text(new Rect(209,y+6,99,32),"站定排眼 2s",14,soft);
        } else Text(new Rect(122,y+5,184,32),"侦查眼   "+b.count+" / 3     持续 90 秒",14,mint);
        int own=v.eyes.Count(e=>e.owner==a);
        string msg=b.removing!=null ? "排眼中   "+Mathf.Max(0,b.finish-Time.time).ToString("0.0")+" 秒" :
            v.armed ? (v.aimValid ? (v.snap>0 ? "推荐眼位 "+v.snap+"   Shift 手动" : "左键插眼    右键取消") : "超距或受阻")+"   "+v.aimDistance.ToString("0.0")+" / 8 米" :
            v.noticeUntil>Time.time ? v.notice :
            own>0 ? "已部署 "+own+"   最早到期 "+Mathf.CeilToInt(v.eyes.Where(e=>e.owner==a).Min(e=>e.expires)-Time.time)+" 秒" :
            baseShop ? "泉水补给   眼位独立携带   "+b.count+" / 3" : "站在敌眼上 2 秒排眼";
        Text(new Rect(18,y+39,292,25),msg,14,b.removing!=null ? gold : v.armed ? v.aimValid ? mint : red : soft);
        if(b.removing!=null)Bar(new Rect(21,y+64,286,3),1-(b.finish-Time.time)/TeamVision.RemoveTime,gold);
        if(shop || !developer)return;
        Box(new Rect(14,640,300,66),line);
        int blueCount=v.eyes.Count(e=>e.team==0);
        Text(new Rect(16,643,294,24),"蓝眼 "+blueCount+"    红眼 "+(v.eyes.Count-blueCount)+"    排眼 "+game.Heroes.Sum(h=>v.Bag(h).cleared),14,soft);
        if(Press(new Rect(21,670,92,29),"F7  遮挡",trace ? mint : soft))trace=!trace;
        string info=v.AreaCount+" 区  "+v.sites.Count+" 点    记录 "+v.IntelCount(0);
        if(trace && game.selection.rig.ProjectGround(Input.mousePosition,0,out var p)) {
            int src=TeamVision.Cell(a.transform.position),dst=TeamVision.Cell(p);
            info="格 "+dst+"   "+(Dist(a.transform.position,p)>12 ? "超范围" : TeamVision.Blocked(src,dst) ? "遮挡" : "通视")+"   草 "+v.Brush(p);
        }
        Text(new Rect(115,668,195,33),info,13,mint);
    }
    internal void EyeLabels() {
        var v=game.Sight;
        foreach(var e in v.eyes) {
            if(!v.Known(0,e))continue;
            var p=game.demo.view.WorldToScreenPoint(e.point+Vector3.up*2.1f);
            if(p.z<=0 || p.x<0 || p.x>Screen.width || p.y<0 || p.y>Screen.height)continue;
            var r=new Rect(p.x-43,Screen.height-p.y-16,86,23);
            Color color=e.team==0 ? mint : red;
            var player=v.Bag(game.Player.actor);
            bool removing=player.removing==e;
            Box(r,color);Text(r,e.team==0 ? "眼  "+Mathf.CeilToInt(e.expires-Time.time)+" 秒" : removing ? "排眼中" : "敌眼",13,color);
            if(removing)Bar(new Rect(r.x,r.yMax+1,r.width,4),1-(player.finish-Time.time)/TeamVision.RemoveTime,gold);
            else if(e.team==0)Bar(new Rect(r.x,r.yMax+1,r.width,2),(e.expires-Time.time)/EyeData.Duration,mint);
        }
    }
}
