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
        var part=NextPart(p,goal,ref used);
        if(part!=null || planned!=null)return part;
        // If the first recipe has no affordable parts, bring forward a useful
        // component of the next item instead of blocking quick-buy at spawn.
        foreach(var alternate in Recommended()){
            if(alternate==goal || p.Inventory.Contains(alternate.id))continue;
            if(p.Price(alternate,out int credit)<=p.Gold && (credit!=0 || p.Inventory.Count<6))return alternate;
            int taken=0;
            var candidate=NextPart(p,alternate,ref taken);
            if(candidate!=null)return candidate;
        }
        return null;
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
                Label(new Rect(76,244,232,32),"Y  快购  ·  "+(goal==offer ? "完成出装" : "下一件 "+goal.name),14,ready,true);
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
        float icon=Mathf.Min(41,r.height-10);
        DrawIcon(new Rect(r.x+6,r.center.y-icon/2,icon,icon),item);
        float x=r.x+icon+10;
        Label(new Rect(x,r.y+2,r.xMax-x-3,r.height-4),item.name+"\n"+(caption ?? (owned ? "已拥有" : item.cost+" 金")),r.width>190 ? 19 : 15,tone);
        if(r.Contains(Event.current.mousePosition) && Event.current.type==EventType.MouseDown && Event.current.button==1){
            direct=item;Event.current.Use();
        }
        if(GUI.Button(r,GUIContent.none,GUIStyle.none))clicked=item;
    }
    static void Link(float x,float y,float x2,float y2){
        float mid=(x+x2)/2;
        Paint(new Rect(x,y,mid-x,2),edge);
        Paint(new Rect(mid,Mathf.Min(y,y2),2,Mathf.Abs(y-y2)+2),edge);
        Paint(new Rect(mid,y2,x2-mid,2),edge);
    }
    void Tile(Rect rect,Item item,HeroProgression p){
        int due=p.Price(item,out int credit);
        bool owned=p.Inventory.Contains(item.id),active=item==selected;
        var tone=active ? coin : owned ? ready : edge;
        Card(rect,tone,active);
        DrawIcon(new Rect(rect.center.x-23,rect.y+6,46,46),item);
        Label(new Rect(rect.x,rect.y+51,rect.width,24),item.name,16,active ? coin : Color.white);
        bool affordable=due<=p.Gold && (credit!=0 || p.Inventory.Count<6);
        Label(new Rect(rect.x,rect.y+74,rect.width,23),owned ? "已装备" : (credit!=0 ? "补 " : "")+due+" 金",15,owned || affordable ? ready : coin);
        if(item==planned)Label(new Rect(rect.x+1,rect.y+5,32,22),"预",14,coin);
        if(rect.Contains(Event.current.mousePosition) && Event.current.type==EventType.MouseDown && Event.current.button==1){
            direct=item;Event.current.Use();
        }
        if(GUI.Button(rect,GUIContent.none,GUIStyle.none))clicked=item;
    }
    void ShopTree(HeroProgression p){
        clicked=direct=null;
        Paint(new Rect(0,0,1280,720),panel);
        Paint(new Rect(0,0,1280,66),new Color(.05f,.12f,.18f));
        Label(new Rect(23,6,276,53),"装备商店     "+p.Gold+" 金",23,coin,true);
        bool home=InShop(combat.Player);
        string status=combat.ShoppingTime ? "备战   "+Mathf.CeilToInt(combat.BuySeconds)+" 秒后出发" :
            home ? "泉水交易   ·   组件自动抵扣" : "可预购   ·   回泉水后交易";
        Label(new Rect(280,9,302,47),status,18,home ? ready : muted,true);
        if(planned!=null && Action(new Rect(584,10,186,45),"查看预购",ready))clicked=planned;
        if(combat.Sight!=null && Action(new Rect(784,10,232,45),"侦查眼   50 金   G",coin)){
            combat.Sight.Buy(combat.Player.actor);shopNotice=combat.Sight.notice;
        }
        if(Action(new Rect(1051,10,204,45),"关闭   P / Esc",muted)){SetShop(false);return;}
        Paint(new Rect(0,65,1280,2),edge);
        for(int i=0;i<Categories.Length;i++){
            var tab=new Rect(14,84+i*83,115,74);
            bool active=i==category;
            if(Action(tab,Categories[i],active ? coin : muted,active))category=i;
            if(active)Paint(new Rect(tab.x,tab.y,5,tab.height),coin);
        }
        if(filter!=category || catalog==null){
            filter=category;page=0;
            catalog=category==0 ? Recommended() : Data.items.Where(i=>category==1 || i.category==Categories[category]).OrderBy(i=>i.cost).ToArray();
            Choose(category==0 ? NextGoal(p) ?? catalog[0] : catalog[0]);
        }
        int pages=(catalog.Length+11)/12;
        if(Event.current.type==EventType.ScrollWheel){
            int step=Event.current.delta.y>0 ? 1 : -1;
            if(Event.current.mousePosition.y>340 && Event.current.mousePosition.x>740 && parents.Length>3)
                parentPage=Mathf.Clamp(parentPage+step,0,(parents.Length-1)/3);
            else page=Mathf.Clamp(page+step,0,pages-1);
            Event.current.Use();
        }
        Label(new Rect(151,72,440,36),category==0 ? combat.Player.label+"   /   推荐出装顺序" : Categories[category]+"   /   按价格排序",18,coin,true);
        if(pages>1){
            if(Action(new Rect(639,73,94,34),"上页",muted))page=(page+pages-1)%pages;
            Label(new Rect(738,72,84,35),(page+1)+" / "+pages,17,muted);
            if(Action(new Rect(828,73,94,34),"下页",muted))page=(page+1)%pages;
        }else Label(new Rect(592,72,330,36),"左键查看   ·   右键购买",16,muted);
        for(int i=0;i<12 && page*12+i<catalog.Length;i++)
            Tile(new Rect(148+i%6*130,114+i/6*106,124,100),catalog[page*12+i],p);
        if(category==0){
            var goal=NextGoal(p);
            Label(new Rect(151,218,525,34),goal==null ? "推荐出装已完成" : "当前目标   "+goal.name+"    ·    实付 "+p.Price(goal,out _)+" 金",17,ready,true);
            var offer=Offer(p,goal);
            if(offer!=null && Action(new Rect(664,220,256,36),"快购  "+offer.name+"  Y",coin,true))direct=offer;
        }
        int shift=category==0 ? -68 : 0;
        Paint(new Rect(148,328+shift,774,2),edge);
        Label(new Rect(148,332+shift,565,35),"合成路径    ·    青色组件已抵扣",17,muted,true);
        if(parents.Length>3){
            if(Action(new Rect(764,333+shift,158,34),"更多升级 "+(parentPage+1)+"/"+((parents.Length+2)/3),muted))
                parentPage=(parentPage+1)%((parents.Length+2)/3);
        }else Label(new Rect(748,333+shift,172,34),parents.Length>0 ? "可升级为" : "终阶装备",16,muted);
        bool can=p.Quote(selected.id,out int price,out var used,out var reason);
        int taken=0;
        var parts=selected.ingredients;
        float center=477+shift*.5f;
        float focus=parts.Length==0 ? 354 : 552;
        if(parts.Length==0 && parents.Length==0)Label(new Rect(160,center-20,180,48),"独立装备",16,muted);
        for(int i=0;i<parts.Length;i++){
            var part=Data.FindItem(parts[i]);
            float y=center+(i-(parts.Length-1)*.5f)*108;
            Link(528,y,focus,center);
            bool supplied=p.TakePart(part.id,ref taken);
            Node(new Rect(352,y-30,176,60),part,supplied,false,supplied ? "已抵扣" : null);
            if(supplied)continue;
            for(int j=0;j<part.ingredients.Length;j++){
                var child=Data.FindItem(part.ingredients[j]);
                float cy=y+(j-(part.ingredients.Length-1)*.5f)*53;
                Link(324,cy,352,y);
                bool have=p.TakePart(child.id,ref taken);
                Node(new Rect(148,cy-24,176,48),child,have,false,have ? "已抵扣" : null);
            }
        }
        Node(new Rect(focus,center-35,177,70),selected,false,true,"实付 "+price+" 金");
        int shown=Mathf.Min(3,parents.Length-parentPage*3);
        for(int j=0;j<shown;j++){
            float y=center+(j-(shown-1)*.5f)*69;
            var parent=parents[parentPage*3+j];
            Link(focus+177,center,751,y);
            Node(new Rect(751,y-30,171,60),parent,false,false,"实付 "+p.Price(parent,out _)+" 金");
        }
        Paint(new Rect(935,81,2,505),edge);
        DrawIcon(new Rect(956,80,54,54),selected);
        Label(new Rect(1020,80,233,54),selected.name,25,coin,true);
        Label(new Rect(951,137,294,102),selected.Description,19,Color.white,true);
        Label(new Rect(951,231,294,97),HeroProgression.Passive(selected.id),17,muted,true);
        if(Action(new Rect(951,333,304,44),planned==selected ? "取消预购" : "预购此装备",planned==selected ? coin : ready)){
            planned=planned==selected ? null : selected;
            shopNotice=planned==null ? "已取消预购" : "已预购 "+planned.name+" · 回泉水按 Y 快购";
        }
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
        Label(new Rect(723,606,532,93),shopNotice!="" ? shopNotice : "点击装备查看合成树 · 右键装备直接购买",19,ready);
        if(direct!=null)Purchase(p,direct);
        else if(clicked!=null)Choose(clicked);
    }
}
