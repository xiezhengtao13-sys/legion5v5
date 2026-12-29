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
        if(game.progression.ShopOpen)return true;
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
        if(Enabled && Press(new Rect(1010,14,119,41),"战况  F9",soft))Toggle();
        if(Press(new Rect(1139,14,127,41),"暂停  Esc",soft))game.Pause(true);
#if UNITY_WEBGL
        if(WebPilot.Touch){
            Box(new Rect(340,597,570,114),line);
            if(Press(new Rect(348,605,132,47),p.Gold+" 金 · 商店",gold))game.progression.SetShop(true);
            if(Press(new Rect(348,656,132,47),"回城",soft))a.Recall();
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
            if(Press(new Rect(838,647,62,54),"跟随",soft))game.selection.rig.SetOverview(false);
            return;
        }
#endif
        Box(new Rect(14,597,306,109),line);
        if(Press(new Rect(24,607,147,37),p.Gold+" 金   商店 B",gold))game.progression.SetShop(true);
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
            Text(new Rect(15,549,304,40),"F 返回战场    空格跟随英雄",15,mint);
            return;
        }
        Box(new Rect(331,597,638,109),line);
        Bar(new Rect(343,608,292,8),u.health/u.maxHealth,mint);
        Text(new Rect(343,618,292,19),"生命  "+(int)u.health+" / "+(int)u.maxHealth,13,mint);
        Bar(new Rect(645,608,218,8),s.Mana/Mathf.Max(1,a.MaxMana),blue);
        Text(new Rect(645,618,218,19),a.MaxMana>0 ? "资源  "+(int)s.Mana+" / "+(int)a.MaxMana : "无消耗",13,blue);
        if(Press(new Rect(873,605,84,31),"回城 R",gold))a.Recall();
        for(int i=0;i<3;i++) {
            float x=343+i*207;
            var skill=s.CurrentSkill(i);float cd=s.Remaining(i);
            bool locked=skill.restored && skill.required>p.Level;
            Rect cell=new Rect(x,641,168,54);
            Box(cell,s.ArmedSlot==i ? gold : cell.Contains(Event.current.mousePosition) ? blue : line);
            if(skill.icon)GUI.DrawTexture(new Rect(x+5,646,44,44),skill.icon,ScaleMode.ScaleToFit);
            Text(new Rect(x+50,643,117,24),"QWE"[i]+"  "+skill.name.Split('/')[0],15,Color.white);
            string note=locked ? skill.required+" 级解锁" : cd>0 ? cd.ToString("0.0")+" 秒" : skill.charges>0 ? "储能 "+s.Charges(i) : s.Mana<skill.cost ? "资源不足" : "就绪";
            Text(new Rect(x+49,668,118,21),"Lv."+p.Rank(i)+"   "+note,12,locked || cd>0 ? soft : mint);
            if(GUI.Button(cell,new GUIContent("",skill.description),GUIStyle.none) && !locked && cd<=0 && u.Alive)s.Arm(i);
            if(p.CanUpgrade(i)) {
                if(Press(new Rect(x+171,641,29,54),"+",gold,"Ctrl + "+"QWE"[i]))p.Upgrade(i);
            } else Text(new Rect(x+170,641,30,54),"·",18,line);
        }
        Bar(new Rect(342,699,615,3),p.NextExperience>0 ? (float)p.Experience/p.NextExperience : 1,gold);
        string tip=GUI.tooltip;
        if(!string.IsNullOrEmpty(tip)) {
            Box(new Rect(331,497,638,93),line);
            GUI.Label(new Rect(344,502,612,84),tip,new GUIStyle(GUI.skin.label){fontSize=15,wordWrap=true,alignment=TextAnchor.MiddleLeft});
        } else {
            string hint=s.ArmedSlot>=0 ? s.Message : p.ActiveLabel();
            if(string.IsNullOrEmpty(hint))hint="右键移动或攻击    Ctrl + Q/W/E 加点    F 全图    Tab 选人    F10 开发者";
            Box(new Rect(331,563,638,29),line);
            Text(new Rect(334,564,632,27),hint,14,soft);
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
        float cd=b.ready-Time.time,active=b.active-Time.time;
        Box(new Rect(14,y,300,70),line);
        if(Press(new Rect(21,y+6,99,32),"G  购眼 50",baseShop && goldLeft>=EyeData.Price ? gold : soft,"在己方泉水购买，最多携带 3 个"))v.Buy(a);
        if(!shop) {
            if(Press(new Rect(125,y+6,83,32),"Z  "+(v.armed ? "取消" : "眼 "+b.count),v.armed ? gold : b.count>0 ? mint : soft))v.AimEye();
            if(Press(new Rect(213,y+6,94,32),"X  "+(active>0 ? "扫描 "+Mathf.CeilToInt(active) : cd>0 ? Mathf.CeilToInt(cd)+" 秒" : "扫描"),active>0 ? gold : cd>0 ? soft : mint))v.Sweep(a);
        } else Text(new Rect(122,y+5,184,32),"侦查眼   "+b.count+" / 3     持续 90 秒",14,mint);
        int own=v.eyes.Count(e=>e.owner==a);
        string msg=b.removing!=null ? "排眼中   "+Mathf.Max(0,b.finish-Time.time).ToString("0.0")+" 秒" :
            v.armed ? (v.aimValid ? (v.snap>0 ? "推荐眼位 "+v.snap+"   Shift 手动" : "左键插眼    右键取消") : "超距或受阻")+"   "+v.aimDistance.ToString("0.0")+" / 8 米" :
            v.noticeUntil>Time.time ? v.notice :
            active>0 ? "靠近敌眼并停留 2 秒排眼" : own>0 ? "已部署 "+own+"   最早到期 "+Mathf.CeilToInt(v.eyes.Where(e=>e.owner==a).Min(e=>e.expires)-Time.time)+" 秒" :
            baseShop ? "泉水补给   眼位独立携带   "+b.count+" / 3" : "插眼 8 米    视野 7 米    扫描 5 米";
        Text(new Rect(18,y+39,292,25),msg,14,b.removing!=null ? gold : v.armed ? v.aimValid ? mint : red : soft);
        if(b.removing!=null)Bar(new Rect(21,y+64,286,3),1-(b.finish-Time.time)/TeamVision.RemoveTime,gold);
        else if(active>0)Bar(new Rect(21,y+64,286,3),active/TeamVision.Duration,gold);
        else if(cd>0)Bar(new Rect(213,y+36,94,2),1-cd/TeamVision.SweepCooldown,mint);
        if(shop || !developer)return;
        Box(new Rect(14,640,300,66),line);
        int blueCount=v.eyes.Count(e=>e.team==0);
        Text(new Rect(16,643,294,24),"蓝眼 "+blueCount+"    红眼 "+(v.eyes.Count-blueCount)+"    排眼 "+game.Heroes.Sum(h=>v.Bag(h).cleared)+"    扫描 "+game.Heroes.Sum(h=>v.Bag(h).scans),14,soft);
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
