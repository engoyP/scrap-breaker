using UnityEngine;

namespace ScrapBreaker
{
    public sealed class HUDController : MonoBehaviour
    {
        public GameBootstrap game;
        static readonly Color Cyan = new Color(0,.94f,1);
        static readonly Color Mint = new Color(.17f,.91f,.61f);
        static readonly Color Amber = new Color(1,.62f,.11f);
        static readonly Color Red = new Color(1,.18f,.33f);
        static readonly Color Back = new Color(.043f,.071f,.125f,.88f);
        static readonly Color Edge = new Color(.118f,.227f,.373f);
        GUIStyle label, number;
        GUISkin skin;
        float width, height;
        int previousWallet;
        float walletPulse;
        int lastTier, lastHp, lockTier, lastBag, lastCapacity, lastCargo, lastBed, lastDistance, lastProgress;
        string walletText, bagText, cargoText, bedHint, targetText, lockText, beaconText, lastArrow, lastDestination, result;
        readonly GUIContent caption = new GUIContent();
        static readonly GUILayoutOption[] Button40 = { GUILayout.Height(40) };
        static readonly GUILayoutOption[] Button54 = { GUILayout.Height(54) };

        void Awake() => useGUILayout = false;
        void LateUpdate() => useGUILayout = !game.state.Interactive;

        void Styles()
        {
            skin = Instantiate(GUI.skin);
            var font = Font.CreateDynamicFontFromOSFont(new[] {"Microsoft YaHei", "SimHei", "Arial"}, 20);
            if (font) skin.font = font;
            skin.button.fontSize = 17;
            skin.label.fontSize = 18;
            label = new GUIStyle(skin.label) {alignment = TextAnchor.MiddleCenter};
            number = new GUIStyle(label) {fontSize = 23, fontStyle = FontStyle.Bold};
            var mono = Font.CreateDynamicFontFromOSFont(new[] {"Cascadia Mono", "Roboto Mono", "Consolas"}, 23);
            if (mono) number.font = mono;
        }

        static void Fill(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x,y,w,h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        static void Plate(float x, float y, float w, float h, Color color)
        {
            Fill(x,y,w,h,Edge);
            Fill(x+1,y+1,w-2,h-2,Back);
            Fill(x,y,4,h,color);
        }

        void Text(float x, float y, float w, string content, Color color, bool digits = false)
        {
            GUI.contentColor = color;
            caption.text = content;
            GUI.Label(new Rect(x,y,w,34), caption, digits ? number : label);
            GUI.contentColor = Color.white;
        }

        void Reticle()
        {
            float x = width / 2, y = height / 2;
            var target = game.aim.Target;
            if (target && game.tool.Current.level < target.data.tier)
            {
                Fill(x-8,y-3,16,12,Amber);
                Fill(x-5,y-10,10,8,Amber);
                Fill(x-3,y-8,6,5,Back);
                int tier = target.data.tier;
                if (lockText == null || lockTier != tier)
                {
                    lockTier = tier;
                    lockText = "需要 LV." + tier + (tier == 2 ? " 圆锯" : " 工具");
                }
                Text(x-120,y+20,240,lockText,Amber);
                return;
            }
            var color = target ? Cyan : Color.white;
            Fill(x-1,y-1,2,2,color);
            for (int i = -1; i <= 1; i += 2)
            {
                Fill(x + i*11-3,y-1,6,2,color);
                Fill(x-1,y+i*11-3,2,6,color);
            }
            if (!target) return;
            float fraction = target.state.hp / target.data.hp;
            for (int i = 0; i < 36; i++)
            {
                float angle = i * Mathf.PI / 18;
                Fill(x + 23*Mathf.Sin(angle)-1,y-23*Mathf.Cos(angle)-1,3,3,i < fraction*36 ? Cyan : Edge);
            }
            int hp = Mathf.CeilToInt(target.state.hp);
            if (targetText == null || lastTier != target.data.tier || lastHp != hp)
            {
                lastTier = target.data.tier;
                lastHp = hp;
                targetText = "T" + lastTier + "  ·  " + hp + " HP";
            }
            Text(x-90,y+26,180,targetText,Cyan);
        }

        void OnGUI()
        {
            if (game.state.Interactive && Event.current.type != EventType.Repaint) return;
            if (!skin) Styles();
            GUI.skin = skin;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            width = Screen.width / scale;
            height = Screen.height / scale;
            float mid = width * .5f;
            if (game.Failed) { Text(0,height/2,width,game.Message,Red); return; }
            var economy = game.Economy;
            var bag = economy.bag;
            float ratio = (float)bag.count / bag.capacity;
            Color bagColor = ratio >= 1 ? Red : ratio >= .85f ? Amber : Cyan;
            var position = game.state.Driving ? game.trike.transform : game.player.transform;
            var home = game.Beacon(out var destination) - position.position;
            home.y = 0;
            float angle = Vector3.SignedAngle(position.forward, home, Vector3.up);
            string arrow = Mathf.Abs(angle) < 14 ? "↑" : angle < 0 ? "←" : "→";
            Plate(mid-182,24,364,44,Mint);
            int distance = (int)home.magnitude;
            if (lastArrow != arrow || lastDestination != destination || lastDistance != distance || lastProgress != game.Cleared)
            {
                lastArrow = arrow;
                lastDestination = destination;
                lastDistance = distance;
                lastProgress = game.Cleared;
                beaconText = arrow + "  " + destination + "  " + distance + " m      /      清理  " +
                    game.Cleared * 100 / game.parts.Length + "%";
            }
            Text(mid-180,28,360,beaconText,Mint);
            Text(mid-245,70,490,game.Objective,Color.white);
            Plate(24,height-124,238,100,bagColor);
            if (bagText == null || lastBag != bag.count || lastCapacity != bag.capacity)
            {
                lastBag = bag.count;
                lastCapacity = bag.capacity;
                bagText = (ratio >= 1 ? "满包返程  " : "背包  ") + bag.count + " / " + bag.capacity;
            }
            if (lastCargo != economy.cargo.count || lastBed != economy.cargo.capacity)
            {
                lastCargo = economy.cargo.count;
                lastBed = economy.cargo.capacity;
                string load = lastCargo + " / " + lastBed;
                cargoText = "车斗  " + load;
                bedHint = "E 装货  ·  Shift + E 取货    " + load;
            }
            if (walletText == null || previousWallet != economy.wallet)
            {
                previousWallet = economy.wallet;
                walletText = "$ " + economy.wallet;
                walletPulse = Time.unscaledTime + .24f;
            }
            Text(28,height-118 - Mathf.Max(0, walletPulse - Time.unscaledTime) * 22,230,walletText,Mint,true);
            Text(24,height-84,238,bagText,bagColor);
            for (int i = 0; i < bag.capacity; i++)
                Fill(39+i*210f/bag.capacity,height-42,210f/bag.capacity-1,7,i < bag.count ? bagColor : Edge);

            Plate(width-271,height-124,247,100,Cyan);
            string hint;
            if (game.state.Driving)
            {
                Text(width-271,height-112,247,cargoText,Cyan);
                Text(width-271,height-76,247,"E 下车  ·  R 脱困",Color.white);
                hint = "驶入绿色卸货坪  ·  空格刹车";
            }
            else
            {
                Reticle();
                Text(width-271,height-114,247,game.tool.index == 0 ? "01   工业手锤" : "02   电动圆锯",Cyan);
                Text(width-271,height-84,247,game.tool.overheated ? "过热冷却" : "左键拆解  /  右键强化",Amber);
                Fill(width-254,height-42,211*game.tool.heat,7,Amber);
                hint = game.aim.AtBed ? bedHint :
                    game.aim.AtSeat ? "E 驾驶三轮车" : game.AtHub ? "F 交付与商店  ·  1 / 2 切换工具" :
                    "靠近零件拾取  ·  回站交付  ·  ESC 菜单";
            }
            // Leave the trike's dashboard clear at the bottom of the driving view.
            Text(mid-335,game.state.Driving ? 104 : height-72,670,game.Message ?? hint,Color.white);
            if (game.state.Interactive) return;

            Fill(0,0,width,height,new Color(0,0,0,.55f));
            Plate(mid-288,height/2-206,576,412,Cyan);
            GUILayout.BeginArea(new Rect(mid-260,height/2-180,520,365));
            switch (game.state.Mode)
            {
                case PlayMode.Shop: ShopUI.Draw(game); break;
                case PlayMode.Draft: PerkDraftUI.Draw(game); break;
                case PlayMode.Victory:
                    GUILayout.Label("清场完成    /    T1 + T2");
                    result ??= "已交付 " + economy.sold + " 件      总收入 $" + (economy.soldBase + economy.bonus);
                    GUILayout.Label(result);
                    if (GUILayout.Button("继续探索", Button54)) game.Panel(PlayMode.Walk);
                    break;
                case PlayMode.Pause:
                    GUILayout.Label("暂停    /    声音");
                    for (int i = 0; i < game.sound.sliders.Length; i++)
                    {
                        GUILayout.Label(AudioManager.Bus[i]);
                        float old = game.sound.sliders[i];
                        float value = GUILayout.HorizontalSlider(old,0,1);
                        if (value != old) game.sound.Volume(i,value);
                    }
                    if (GUILayout.Button("保存进度    F5",Button40)) game.Save();
                    if (GUILayout.Button("继续    ESC",Button40)) game.Panel(PlayMode.Walk);
                    break;
            }
            GUILayout.EndArea();
            if (game.Message != null) Text(mid-245,height/2+164,490,game.Message,Mint);
        }
    }
}
