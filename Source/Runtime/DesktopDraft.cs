using UnityEngine;
using System;
using System.Linq;
using Loadout=MapLoadoutSelection.Loadout;

public sealed partial class LegionMatch {
    int draftPage,draftPreview=-1;
    string draftId;
    string[] skinKeys,weaponKeys;
    string draftSkin;
    bool cameraPanel;
    static bool Tile(Rect rect,string name,bool current){
        bool click=Press(rect,name,current ? gold : soft);
        if(current){
            Fill(new Rect(rect.x+1,rect.y+1,rect.width-2,rect.height-2),new Color(.95f,.75f,.36f,.12f));
            Fill(new Rect(rect.x+1,rect.yMax-4,rect.width-2,3),gold);
        }
        return click;
    }
    internal void Draft(MapLoadoutSelection menu,RenderTexture image,Loadout[] heroes){
        var hero=menu.Selected;
        if(hero==null)return;
        if(draftId!=hero.heroId){
            draftId=hero.heroId;draftPage=Math.Max(0,Array.FindIndex(heroes,h=>h.heroId==draftId)/10);
            skinKeys=menu.loadouts.Where(x=>x.heroId==draftId).Select(x=>x.skinId).Distinct().ToArray();
            draftSkin=null;draftPreview=-1;
        }
        if(draftSkin!=hero.skinId){
            draftSkin=hero.skinId;
            weaponKeys=menu.loadouts.Where(x=>x.heroId==draftId && x.skinId==draftSkin).Select(x=>x.weaponId).Distinct().ToArray();
        }
        int pages=(heroes.Length+9)/10;
        Fill(new Rect(0,0,1280,720),new Color(.018f,.05f,.08f,.68f));
        Box(new Rect(152,24,1087,672),line);
        Fill(new Rect(154,26,407,668),new Color(.045f,.095f,.14f));
        Fill(new Rect(152,24,1087,3),gold);
        Text(new Rect(171,43,374,45),hero.heroName,29,Color.white);
        int extra=Array.IndexOf(special,hero.heroId);
        string preferred=extra<0 ? "" : "推荐"+roles[extra]+"    ·    ";
        for(int k=0;k<pools.Length;k++)if(pools[k].Contains(hero.heroId)){preferred="推荐"+roles[k]+"    ·    ";break;}
        Text(new Rect(171,88,374,29),preferred+(hero.range>=4 ? "远程普攻" : "近战普攻"),16,mint);
        if(image)GUI.DrawTexture(new Rect(176,127,360,374),image,ScaleMode.ScaleToFit,false);
        if(Press(new Rect(182,433,58,39),"左转",soft))menu.RotatePreview(-45);
        if(Press(new Rect(475,433,58,39),"右转",soft))menu.RotatePreview(45);
        if(hero.skills!=null && hero.skills.Length>=3){
            var info=hero.skills;
            for(int i=0;i<3;i++){
                var g=new Rect(177+123*i,509,114,47);
                if(Tile(g,"QWE"[i]+"  "+ShortName(info[i].name),draftPreview==i))draftPreview=draftPreview==i ? -1 : i;
            }
            var ability=info[Math.Max(0,draftPreview)];
            bool passive=draftPreview<0 && !string.IsNullOrEmpty(ability.passiveName);
            var icon=passive ? ability.passiveIcon : ability.icon;
            if(icon)GUI.DrawTexture(new Rect(180,572,53,53),icon,ScaleMode.ScaleToFit);
            string heading=passive ? "被动  ·  "+ability.passiveName : ability.name+"   ·   冷却 "+ability.cooldown.ToString("0.#")+" 秒";
            Text(new Rect(245,566,288,30),heading,16,gold,TextAnchor.MiddleLeft);
            GUI.Label(new Rect(245,598,291,81),passive ? ability.passiveText : ability.description,
                new GUIStyle(GUI.skin.label){fontSize=14,wordWrap=true,clipping=TextClipping.Clip});
        }
        Text(new Rect(591,42,300,45),"选择英雄",24,Color.white,TextAnchor.MiddleLeft);
        Text(new Rect(948,44,115,39),(draftPage+1)+"  /  "+pages,16,soft);
        int delta=0;
        if(Press(new Rect(1056,43,68,39),"上页",soft))delta=-1;
        if(Press(new Rect(1135,43,68,39),"下页",soft))delta=1;
        if(Event.current.type==EventType.ScrollWheel && new Rect(580,38,640,178).Contains(Event.current.mousePosition)){
            delta=Event.current.delta.y>0 ? 1 : -1;Event.current.Use();
        }
        draftPage=(draftPage+pages+delta)%pages;
        int select=-1;
        for(int i=0;i<10 && draftPage*10+i<heroes.Length;i++){
            var h=heroes[draftPage*10+i];
            if(Tile(new Rect(592+i%5*124,95+i/5*55,115,48),h.heroName,h.heroId==hero.heroId) && h.heroId!=hero.heroId)
                select=Array.IndexOf(menu.loadouts,h);
        }
        Text(new Rect(592,223,99,39),"分路",17,soft,TextAnchor.MiddleLeft);
        for(int i=0;i<roles.Length;i++)
            if(Tile(new Rect(687+i*87,220,80,44),roles[i],position==i))position=i;
        Text(new Rect(592,288,99,39),"外观",17,soft,TextAnchor.MiddleLeft);
        float width=520f/skinKeys.Length;
        for(int i=0;i<skinKeys.Length;i++){
            var skin=skinKeys[i];
            if(Tile(new Rect(687+i*width,285,width-7,44),i==0 ? "经典" : "造型 "+i,hero.skinId==skin) && hero.skinId!=skin){
                select=Array.FindIndex(menu.loadouts,x=>x.heroId==hero.heroId && x.skinId==skin && x.weaponId==hero.weaponId);
                if(select<0)select=Array.FindIndex(menu.loadouts,x=>x.heroId==hero.heroId && x.skinId==skin);
            }
        }
        Text(new Rect(592,352,99,39),"武器",17,soft,TextAnchor.MiddleLeft);
        width=520f/weaponKeys.Length;
        for(int i=0;i<weaponKeys.Length;i++){
            var weapon=weaponKeys[i];
            if(Tile(new Rect(687+i*width,349,width-7,44),i==0 ? "默认" : "武器 "+i,hero.weaponId==weapon) && hero.weaponId!=weapon)
                select=Array.FindIndex(menu.loadouts,x=>x.heroId==hero.heroId && x.skinId==hero.skinId && x.weaponId==weapon);
        }
        Text(new Rect(592,418,99,39),"难度",17,soft,TextAnchor.MiddleLeft);
        for(int i=0;i<3;i++)if(Tile(new Rect(687+i*99,414,91,44),tiers[i],difficulty==i))difficulty=i;
        if(Press(new Rect(996,414,203,44),"切换阵容   "+(lineup+1)+" / 9",soft))lineup=(lineup+1)%9;
        Fill(new Rect(594,481,604,1),line);
        if(Press(new Rect(594,500,127,39),cameraPanel ? "操作说明" : "镜头设置",soft))cameraPanel=!cameraPanel;
        if(Press(new Rect(734,500,127,39),"开发者界面",soft))developer=true;
        Text(new Rect(882,499,319,41),Enabled ? "跟随兵线推进，摧毁敌方主水晶" : "自由练习技能和出装",16,mint);
        if(cameraPanel){
            Text(new Rect(593,550,106,35),"缩放 "+menu.rig.followZoom.ToString("0.0"),15,soft);
            menu.rig.SetZoom(GUI.HorizontalSlider(new Rect(704,561,166,25),menu.rig.followZoom,8,24));
            Text(new Rect(903,550,106,35),"俯角 "+menu.rig.pitch.ToString("0"),15,soft);
            menu.rig.SetPitch(GUI.HorizontalSlider(new Rect(1020,561,176,25),menu.rig.pitch,45,70));
        }else Text(new Rect(587,547,621,42),"右键移动与攻击     Q W E 施法     Y 快购     P 商店     B 回城",16,soft);
        if(select>=0)menu.Select(select);
        Rect start=new Rect(593,602,607,65);
        Fill(start,start.Contains(Event.current.mousePosition) ? new Color(1,.88f,.59f) : gold);
        Text(start,Enabled ? "开始 5v5 对战    ·    "+roles[position]+"    /    "+tiers[difficulty] : "进入自由练习",22,ink);
        if(GUI.Button(start,GUIContent.none,GUIStyle.none))menu.EnterMap();
    }
}
