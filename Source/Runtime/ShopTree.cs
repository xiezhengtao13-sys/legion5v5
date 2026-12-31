using UnityEngine;
using System.Linq;
using Item=BattleData.Item;

// Every node is a navigation target. Prices and purchases use the same inventory quote.
public sealed partial class BattleProgression {
    static readonly Color panel=new Color(.035f,.078f,.118f),tile=new Color(.065f,.14f,.18f),
        edge=new Color(.16f,.32f,.37f),muted=new Color(.72f,.83f,.86f),coin=new Color(1,.83f,.49f),
        ready=new Color(.43f,.95f,.8f);
    Item selected,planned;
    Item[] recommended;
    string quickMessage="";
    float quickUntil;
    Item[] Recommended(){
        if(recommended==null){
            var ids=combat.Legion?.PlayerPlan?.plan;
            recommended=ids?.Select(id=>Data.FindItem(id)).Where(x=>x!=null).Distinct().ToArray();
            if(recommended==null || recommended.Length==0)recommended=Data.items.OrderBy(i=>i.cost).Take(6).ToArray();
        }
        return recommended;
    }
    Item NextGoal(HeroProgression p){
        if(planned!=null)return planned;
        foreach(var item in Recommended())if(!p.Inventory.Contains(item.id))return item;
        return null;
    }
    internal bool HasPlan=>planned!=null || quickVisible;
    bool quickVisible;
    Item Offer(HeroProgression p,Item goal){
        if(goal==null || !combat.Player.Alive || !InShop(combat.Player))return null;
        if(p.Price(goal,out int mask)<=p.Gold && (mask!=0 || p.Inventory.Count<6))return goal;
        int used=0;
        return NextPart(p,goal,ref used);
    }
    void Purchase(HeroProgression p,Item item){
        if(p.Buy(item.id)){
            if(planned==item)planned=null;
            if(category==0 || planned!=null)Choose(NextGoal(p) ?? item);
            sellSlot=-1;
        }
        shopNotice=quickMessage=p.Message;quickUntil=Time.unscaledTime+2;
    }
    internal void QuickBuy(HeroProgression p){
        var offer=Offer(p,NextGoal(p));
        if(offer!=null)Purchase(p,offer);else {SetShop(true);shopNotice=InShop(combat.Player) ? "当前金币或装备栏不足，查看推荐配方" : "在己方泉水内可快速购买";}
    }
    internal void PlanHud(HeroProgression p){
        quickVisible=false;
        bool desktop=true;
#if UNITY_WEBGL
        desktop=!WebPilot.Touch;
#endif
        if(desktop && combat.Player.Alive && InShop(combat.Player)){
            var goal=NextGoal(p);
            var offer=Offer(p,goal);
            if(offer!=null){
                quickVisible=true;
                var box=new Rect(14,211,300,70);
                Card(box,coin,true);
                DrawIcon(new Rect(21,220,49,49),offer);
                Label(new Rect(76,213,230,31),offer.name+"   "+p.Price(offer,out _)+" 金",17,coin,true);
                Label(new Rect(76,244,232,32),"Y  快购  ·  "+(goal==offer ? "完成出装" : "合成 "+goal.name),14,ready,true);
                if(GUI.Button(box,GUIContent.none,GUIStyle.none))Purchase(p,offer);
            }
            if(Time.unscaledTime<quickUntil && quickMessage!=""){
                Paint(new Rect(14,287,300,35),panel);
                Label(new Rect(19,288,291,32),quickMessage,16,ready);
            }
            if(quickVisible)return;
        }
        var target=desktop ? NextGoal(p) : planned;
        if(target==null)return;
        quickVisible=true;
        int due=p.Price(target,out int mask);
        bool space=p.Inventory.Count<6 || mask!=0;
        string action=!space ? "装备栏已满" : due>p.Gold ? "还差 "+(due-p.Gold)+" 金" :
            InShop(combat.Player) ? "P 打开商店合成" : "回城购买";
        var rect=new Rect(14,210,300,57);
        Card(rect,space && due<=p.Gold ? ready : coin);
        DrawIcon(new Rect(21,216,44,44),target);
        Label(new Rect(74,212,229,52),target.name+"  ·  "+due+" 金\n"+action,17,coin,true);
        Paint(new Rect(74,262,230*Mathf.Clamp01((target.cost-due+p.Gold)/(float)Mathf.Max(1,target.cost)),3),ready);
        if(GUI.Button(rect,GUIContent.none,GUIStyle.none)){SetShop(true);Choose(target);}
    }
    // Reserve owned parts once in the same traversal order used by Price.
    Item NextPart(HeroProgression p,Item goal,ref int taken){
        foreach(var id in goal.ingredients){
            if(p.TakePart(id,ref taken))continue;
            var part=Data.FindItem(id);
            int price=p.Price(part,out int slots);
            if((slots&taken)==0 && price<=p.Gold && (slots!=0 || p.Inventory.Count<6))return part;
            var child=NextPart(p,part,ref taken);
            if(child!=null)return child;
        }
        return null;
    }
    Item[] catalog,parents;
    int page,parentPage,sellSlot=-1,filter=-1;
    string shopNotice="";
    readonly System.Collections.Generic.Dictionary<int,GUIStyle> fonts=new System.Collections.Generic.Dictionary<int,GUIStyle>();
    static void Paint(Rect r,Color c) {
        var old=GUI.color;GUI.color=c;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;
    }
    void Label(Rect r,string text,int size,Color color,bool left=false) {
        int key=left ? -size : size;
        if(!fonts.TryGetValue(key,out var style)){
            style=new GUIStyle(GUI.skin.label){fontSize=size,alignment=left ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter,
                wordWrap=true,clipping=TextClipping.Clip};fonts[key]=style;
        }
        style.normal.textColor=color;GUI.Label(r,text,style);
    }
    static void Card(Rect r,Color color,bool active=false){
        Paint(r,r.Contains(Event.current.mousePosition) ? Color.white : color);
        Paint(new Rect(r.x+2,r.y+2,r.width-4,r.height-4),active ? new Color(.09f,.27f,.29f) : tile);
    }
    bool Action(Rect r,string text,Color color,bool active=false){
        Card(r,color,active);Label(r,text,20,color);return GUI.Button(r,GUIContent.none,GUIStyle.none);
    }
    void Choose(Item item){
        selected=item;sellSlot=-1;shopNotice="";parentPage=0;
        parents=Data.items.Where(i=>i.ingredients.Contains(item.id)).OrderBy(i=>i.cost).ToArray();
    }
    Item clicked,direct;
    void Node(Rect r,Item item,bool owned=false,bool current=false,string caption=null) {
        var tone=current ? coin : owned ? ready : muted;
        Card(r,owned||current ? tone : edge,current);
        float icon=r.width>190 ? 48 : 30;
        DrawIcon(new Rect(r.x+6,r.center.y-icon/2,icon,icon),item);
        float x=r.x+icon+10;
        Label(new Rect(x,r.y+2,r.xMax-x-3,r.height-4),item.name+"\n"+(caption ?? (owned ? "已拥有" : item.cost+" 金")),r.width>190 ? 19 : 15,tone);
        if(r.Contains(Event.current.mousePosition) && Event.current.type==EventType.MouseDown && Event.current.button==1){
            direct=item;Event.current.Use();
        }
        if(GUI.Button(r,GUIContent.none,GUIStyle.none))clicked=item;
    }
    static void Branch(float x,float y,float child,float bottom){
        float mid=(y+bottom)*.5f;
        Paint(new Rect(x-1,y,2,mid-y+1),edge);Paint(new Rect(Mathf.Min(x,child),mid,Mathf.Abs(x-child)+1,2),edge);
        Paint(new Rect(child-1,mid,2,bottom-mid),edge);
    }
    void ShopTree(HeroProgression p){
        clicked=direct=null;
        Paint(new Rect(0,0,1280,720),panel);
        Label(new Rect(24,8,229,57),"装备商店    "+p.Gold+" 金",24,coin,true);
        bool home=InShop(combat.Player);
        Label(new Rect(252,11,301,52),home ? "泉水交易 · 组件自动抵扣" : "可浏览 · 回泉水后交易",19,home ? ready : muted);
        if(combat.Sight!=null && Action(new Rect(731,10,230,48),"侦查眼  50 金  ·  G",coin)){
            combat.Sight.Buy(combat.Player.actor);shopNotice=combat.Sight.notice;
        }
        if(planned!=null && Action(new Rect(552,10,169,48),"查看目标",ready))clicked=planned;
        if(Action(new Rect(1068,10,191,48),"关闭  P / Esc",muted)){SetShop(false);return;}
        Paint(new Rect(18,66,1244,2),edge);
        for(int i=0;i<Categories.Length;i++)if(Action(new Rect(20+i*64,80,61,48),Categories[i],i==category ? ready : muted,i==category))category=i;
        if(filter!=category || catalog==null){
            filter=category;page=0;
            catalog=category==0 ? Recommended() : Data.items.Where(i=>category==1 || i.category==Categories[category]).OrderBy(i=>i.cost).ToArray();
            Choose(category==0 ? NextGoal(p) ?? catalog[0] : catalog[0]);
        }
        int pages=(catalog.Length+5)/6;
        if(Event.current.type==EventType.ScrollWheel){
            int step=Event.current.delta.y>0 ? 1 : -1;
            if(Event.current.mousePosition.x>414 && parents.Length>3)
                parentPage=Mathf.Clamp(parentPage+step,0,(parents.Length-1)/3);
            else page=Mathf.Clamp(page+step,0,pages-1);
            Event.current.Use();
        }
        for(int i=0;i<6 && page*6+i<catalog.Length;i++){
            var item=catalog[page*6+i];
            int due=p.Price(item,out int mask);
            string summary=mask!=0 ? "补 "+due+" 金" : item.cost+" 金";
            if(p.Inventory.Contains(item.id))summary+=" · 已有";
            if(item==planned)summary+=" · 目标";
            Node(new Rect(20,137+i*65,381,61),item,due<=p.Gold && (mask!=0 || p.Inventory.Count<6),item==selected,summary);
        }
        if(pages==1)Label(new Rect(20,535,380,50),"左键查看配方   ·   右键直接购买",18,muted);
        else {
        if(Action(new Rect(20,535,119,50),"上一页",muted))page=(page+pages-1)%pages;
        Label(new Rect(143,536,133,48),(page+1)+" / "+pages,20,muted);
        if(Action(new Rect(282,535,119,50),"下一页",muted))page=(page+1)%pages;
        }
        Paint(new Rect(414,82,2,504),edge);Paint(new Rect(932,82,2,504),edge);
        Label(new Rect(428,77,304,39),parents.Length==0 ? "已是终阶装备" : "可升级为  ·  点击查看",19,ready,true);
        if(parents.Length>3 && Action(new Rect(760,74,157,43),"更多 "+(parentPage+1)+"/"+((parents.Length+2)/3),muted))parentPage=(parentPage+1)%((parents.Length+2)/3);
        int shown=Mathf.Min(3,parents.Length-parentPage*3);
        for(int j=0;j<shown;j++){
            float x=675+(j-(shown-1)*.5f)*165;
            Branch(x,182,675,205);
            var parent=parents[parentPage*3+j];
            int extra=p.Price(parent,out int credit);
            Node(new Rect(x-80,121,160,61),parent,extra<=p.Gold,false,(credit!=0 ? "补 " : "")+extra+" 金");
        }
        bool can=p.Quote(selected.id,out int price,out var used,out var reason);
        Node(new Rect(548,205,254,70),selected,false,true,"实付 "+price+" 金");
        int taken=0;
        var parts=selected.ingredients;
        if(parts.Length==0)Label(new Rect(428,317,490,96),"基础装备 · 可直接购买\n点击上方装备查看升级路线",20,muted);
        for(int i=0;i<parts.Length;i++){
            var part=Data.FindItem(parts[i]);float x=675+(i-(parts.Length-1)*.5f)*247;
            Branch(675,275,x,312);
            bool supplied=p.TakePart(part.id,ref taken);
            Node(new Rect(x-111,312,222,66),part,supplied,false,supplied ? "已抵扣" : null);
            if(supplied)continue;
            for(int j=0;j<part.ingredients.Length;j++){
                var child=Data.FindItem(part.ingredients[j]);
                float cx=x+(j-(part.ingredients.Length-1)*.5f)*121;
                Branch(x,378,cx,414);
                bool have=p.TakePart(child.id,ref taken);
                Node(new Rect(cx-59,414,118,86),child,have,false,have ? "已抵扣" : null);
            }
        }
        if(Action(new Rect(428,522,221,58),planned==selected ? "取消目标" : "设为购买目标",planned==selected ? coin : ready)){
            planned=planned==selected ? null : selected;
            shopNotice=planned==null ? "已取消购买目标" : "已追踪 "+planned.name+" · 战场左侧可查看差价";
        }
        if(planned!=null && planned!=selected){
            if(Action(new Rect(662,522,253,58),"返回 "+planned.name,coin))clicked=planned;
        }else Label(new Rect(662,522,253,58),"青色组件已抵扣",18,muted);
        Label(new Rect(951,80,294,54),selected.name,25,coin,true);
        Label(new Rect(951,137,294,102),selected.Description,19,Color.white,true);
        Label(new Rect(951,242,294,134),HeroProgression.Passive(selected.id),17,muted,true);
        Label(new Rect(951,380,303,42),"总价 "+selected.cost+"   抵扣 "+(selected.cost-price),19,muted,true);
        if(Action(new Rect(951,425,304,63),(parts.Length==0 ? "购买" : "合成")+"   "+price+" 金",can ? ready : muted,can)){
            Purchase(p,selected);
            used=System.Array.Empty<int>();
        }
        Label(new Rect(951,492,304,43),can ? "消耗 "+used.Length+" 件组件" : reason,17,can ? ready : coin);
        if(sellSlot<0 && !can && InShop(combat.Player) && combat.Player.Alive){
            int reserved=0;
            var part=NextPart(p,selected,ref reserved);
            if(part!=null && Action(new Rect(951,541,304,45),"先买 "+part.name+" · "+p.Price(part,out _)+" 金",ready,true)){
                Purchase(p,part);
            }
        }
        if(sellSlot>=0 && sellSlot<p.Inventory.Count && Action(new Rect(951,541,304,45),"出售所选  +"+selected.sell+" 金",coin)){
            p.Sell(sellSlot);shopNotice=p.Message;sellSlot=-1;
        }
        Paint(new Rect(18,597,1244,2),edge);
        Label(new Rect(20,610,155,84),"已装备 "+p.Inventory.Count+"/6\n点击查看",18,muted);
        for(int i=0;i<6;i++){
            var rect=new Rect(181+i*87,610,80,83);Card(rect,sellSlot==i ? coin : used.Contains(i) ? ready : edge);
            if(i>=p.Inventory.Count)continue;
            var held=Data.FindItem(p.Inventory[i]);DrawIcon(new Rect(rect.x+9,rect.y+10,62,62),held);
            if(GUI.Button(rect,GUIContent.none,GUIStyle.none)){Choose(held);sellSlot=i;}
        }
        Label(new Rect(723,606,532,93),shopNotice!="" ? shopNotice : "点击装备查看合成树 · 青色背包格将参与合成",19,ready);
        if(direct!=null)Purchase(p,direct);
        else if(clicked!=null)Choose(clicked);
    }
}
