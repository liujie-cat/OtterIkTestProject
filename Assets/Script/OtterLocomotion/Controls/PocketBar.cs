using UnityEngine;
using static UnityEngine.Mathf;

namespace OtterLocomotion
{
    // The bar reads the existing item identities. It never owns a second inventory.
    public sealed class PocketBar
    {
        const int Width = 400, Height = 74, Cell = 128;
        static readonly string[] Keys = { "1", "2", "3" };
        static readonly string[] Chinese = { "物品", "橡果", "松果", "浮木", "石子", "贝壳", "螃蟹", "龙虾", "贝肉", "蟹肉", "虾肉", "鱼肉" };
        static readonly string[] English = { "Item", "Acorn", "Cone", "Stick", "Stone", "Shell", "Crab", "Lobster", "Clam", "Crab meat", "Shrimp", "Fish" };
        readonly int[] shown = { -1, -1, -1 };
        readonly float[] glowUntil = new float[SurfacePickup.Capacity];
        readonly Texture2D[] plates = new Texture2D[3];
        Texture2D atlas, panel;
        RenderTexture texture;
        int content = -1;
        Font localFont;
        bool zh;
        static readonly Color Ink = new Color32(28, 55, 59, 255), Honey = new Color32(255, 220, 137, 255),
            Paper = new Color32(255, 250, 222, 255), Mist = new Color32(169, 205, 195, 255);

        public static Rect Bounds(float bottom)
        {
            float scale = Min(Clamp(Screen.width / 1536f, 1f, 1.5f), Min((Screen.width - 12f) / Width, (Screen.height - bottom - 4f) / Height));
            float w = Max(1, Round(Width * scale)), h = Max(1, Round(Height * scale));
            return new Rect(Round((Screen.width - w) * .5f), Screen.height - bottom - h, w, h);
        }

        // Screen input uses a bottom-left origin. Zero is the footer or a gutter.
        public static int Hit(Vector2 screen, float bottom)
        {
            Rect box = Bounds(bottom);
            screen.y = Screen.height - screen.y;
            if (!box.Contains(screen)) return -1;
            float x = (screen.x - box.x) * Width / box.width - 4;
            float y = (screen.y - box.y) * Height / box.height;
            if (y < 4 || y >= 48 || x < 0 || x % 132 >= Cell) return 0;
            return Min(3, 1 + (int)(x / 132));
        }

        string Item(int kind) => kind < 0 ? (zh ? "空" : "Empty") : (zh ? Chinese : English)[kind];

        public void Draw(SurfacePickup bag, float bottom, int hover = -1)
        {
            if (Event.current.type != EventType.Repaint) return;
            var rect = Bounds(bottom);
            GUI.DrawTexture(rect, Render(bag, rect, hover));
        }

        // Cache the strip between changes. Offscreen replays can read the
        // very same texture without a visible window or an IMGUI repaint.
        public RenderTexture Render(SurfacePickup bag, Rect rect, int hover = -1)
        {
            if (!atlas) Init();
            int Kind(int id) => id < 0 ? -1 : (int)bag.KindOf(id);
            int hand = Kind(bag.HandItem), chest = Kind(bag.ChestItem);
            int key = (hand + 1) + 16 * (chest + 1) + (bag.CanWithdraw ? 256 : 0);
            bool full = true;
            bool Lit(int i) => hover == i + 1 || Time.unscaledTime < glowUntil[i];
            for (int i = 0; i < SurfacePickup.Capacity; i++)
            {
                int id = bag.PocketItem(i);
                bool filled = id >= 0;
                full &= filled;
                if (id != shown[i])
                {
                    shown[i] = id;
                    if (filled) glowUntil[i] = Time.unscaledTime + .5f;
                }
                key = key * 32 + Kind(id) + 1 + (filled && Lit(i) ? 16 : 0);
            }
            if (!texture || texture.width != (int)rect.width || texture.height != (int)rect.height)
            {
                if (texture) Object.Destroy(texture);
                texture = new RenderTexture((int)rect.width, (int)rect.height, 0) {
                    filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave
                };
            }
            if (content == key && texture.IsCreated()) return texture;
            float s = rect.width / Width;
            Rect R(int x, int y, int w, int h) => new Rect(Round(s*x), Round(s*y), Round(s*w), Round(s*h));
            var previous = RenderTexture.active;
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            try
            {
                RenderTexture.active = texture;
                GL.sRGBWrite = QualitySettings.activeColorSpace == ColorSpace.Linear;
                GL.LoadPixelMatrix(0, texture.width, texture.height, 0);
                GL.Clear(false,true,Color.clear);
                Graphics.DrawTexture(R(0,0,Width,Height), panel);
                for (int i = 0; i < SurfacePickup.Capacity; i++)
                {
                    int kind = Kind(shown[i]), x = 4 + 132*i;
                    bool filled = kind >= 0;
                    Graphics.DrawTexture(R(x,4,Cell,44),plates[filled ? Lit(i) ? 2 : 1 : 0]);
                    Text(R(x+6,15,22,22), Keys[i], filled ? Ink : Mist, RoundToInt(15*s));
                    Graphics.DrawTexture(R(x+31,10,32,32),atlas,new Rect((kind+1)/13f,0,1f/13,1),0,0,0,0);
                    Text(R(x+62,4,64,44), Item(kind), filled ? Paper : Mist, RoundToInt((zh ? 16 : 12)*s));
                }
                string footer;
                string hint = full ? (zh ? "口袋已满" : "Pocket full") :
                    hand < 0 && chest >= 0 ? (zh ? "轻按 Q 再按住 Q" : "Tap Q, then hold Q") :
                    (zh ? "双按 Q 收纳" : "Q twice to store");
                if (hand >= 0 || chest >= 0)
                    footer = zh ? $"手中  {Item(hand)}      胸前  {Item(chest)}      ·      {hint}"
                                : $"Paws  {Item(hand)}     Chest  {Item(chest)}     ·     {hint}";
                else if (!bag.CanWithdraw)
                    footer = zh ? $"{hint}     ·     仰泳时按 1–3 取出" : $"{hint}    ·    Float on back to take";
                else
                    footer = zh ? $"{hint}     ·     1–3 取出     ·     Shift + 1–3 放胸前"
                                : $"{hint}    ·    1–3 Take    ·    Shift + 1–3 Chest";
                Text(R(2,47,Width-4,25),footer, full ? Honey : Paper, RoundToInt((zh ? 13 : 12)*s));
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = previous;
                GL.sRGBWrite = srgb;
            }
            content = key;
            return texture;
        }

        void Text(Rect r, string text, Color color, int size)
        {
            const FontStyle style = FontStyle.Bold;
            size = Max(8,size);
            localFont.RequestCharactersInTexture(text,size,style);
            int width = 0, top = 0, bottom = 0;
            foreach (char c in text)
            {
                if (!localFont.GetCharacterInfo(c,out var glyph,size,style)) continue;
                width += glyph.advance;
                top = Max(top,glyph.maxY);
                bottom = Min(bottom,glyph.minY);
            }
            float x = Round(r.center.x-width*.5f), baseline = Round(r.center.y+(top+bottom)*.5f);
            void Point(Vector2 uv, float px, float py)
            {
                GL.TexCoord2(uv.x,uv.y);
                GL.Vertex3(px,py,0);
            }
            localFont.material.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(GL.sRGBWrite ? color.linear : color);
            foreach (char c in text)
            {
                if (!localFont.GetCharacterInfo(c,out var glyph,size,style)) continue;
                Point(glyph.uvTopLeft, x+glyph.minX,baseline-glyph.maxY);
                Point(glyph.uvTopRight, x+glyph.maxX,baseline-glyph.maxY);
                Point(glyph.uvBottomRight,x+glyph.maxX,baseline-glyph.minY);
                Point(glyph.uvBottomLeft,x+glyph.minX,baseline-glyph.minY);
                x += glyph.advance;
            }
            GL.End();
        }

        void Init()
        {
            foreach (string name in Font.GetOSInstalledFontNames())
            {
                if (name != "Microsoft YaHei" && name != "Microsoft YaHei UI" && name != "PingFang SC" && name != "Noto Sans CJK SC") continue;
                localFont = Font.CreateDynamicFontFromOSFont(name, 16);
                zh = localFont && localFont.HasCharacter('贝');
                break;
            }
            if (!localFont) localFont = Font.CreateDynamicFontFromOSFont(new[] { "Arial", "Liberation Sans", "DejaVu Sans" }, 16);
            panel = Plate(Width, Height, -1);
            for (int i = 0; i < plates.Length; i++) plates[i] = Plate(Cell, 44, i);
            atlas = Icons();
        }

        public void Dispose()
        {
            if (!atlas) return;
            Object.Destroy(texture);
            Object.Destroy(localFont);
            Object.Destroy(atlas);
            Object.Destroy(panel);
            foreach (var plate in plates) Object.Destroy(plate);
        }

        static Texture2D Pixels(int w, int h, Color32[] pixels)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            t.SetPixels32(pixels);
            t.Apply(false, true);
            return t;
        }

        static Texture2D Plate(int w, int h, int state)
        {
            var pixels = new Color32[w*h];
            Color32 rim = state == 2 ? Honey : state == 1 ? new Color32(100,178,157,255) :
                state == 0 ? new Color32(60,98,98,255) : new Color32(12,37,46,240);
            Color32 face = state == 2 ? new Color32(49,111,103,255) : state == 1 ? new Color32(31,80,81,255) :
                state == 0 ? new Color32(22,49,59,255) : new Color32(9,33,43,235);
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int dx = Min(x,w-x-1), dy = Min(y,h-y-1);
                if (dx+dy < 4) continue;
                Color32 c = dx < 2 || dy < 2 || dx+dy < 6 ? rim : face;
                if (state >= 0 && Abs(x-16.5f) < 11 && Abs(y-21.5f) < 11 && Abs(x-16.5f)+Abs(y-21.5f) < 19)
                    c = state == 0 ? new Color32(42,74,78,255) : Honey;
                pixels[y*w+x] = c;
            }
            return Pixels(w,h,pixels);
        }

        // One point-filtered strip, in CatchKind order after the empty cell.
        static Texture2D Icons()
        {
            const string palette = ".oghwybraustfpk";
            Color32[] colors = { default, new Color32(117,168,158,255), new Color32(95,158,73,255),
                new Color32(186,223,94,255), new Color32(255,245,205,255), new Color32(255,198,96,255),
                new Color32(160,91,49,255), new Color32(196,70,55,255), new Color32(255,141,85,255),
                new Color32(90,114,139,255), new Color32(152,184,195,255), new Color32(206,227,214,255),
                new Color32(248,188,147,255), new Color32(245,126,132,255), new Color32(64,47,57,255) };
            string[] sprites = {
                ".....oo/....o..o/...o....o/..o......o/.o........o/o..........o/o..........o/.o........o/..o......o/...o....o/....o..o/.....oo",
                "...yyyy/..ywwyyy/.ywwyyyya/ywwyyyyyaa/yyyyyyyyaa/yyyyyyaaaa/ayyyyaaaab/aaaaaaaabb/.aaaaabbb/..bbbbbb",
                ".......b.hhgg/......bbhhgg/.....bbbggg/...ayyyybb/..byayayaab/.bayayayabb/.bbabababbb/.wwbbbbbbba/.ywyyyaaaba/.ywyyyaaab/..yyyaaabb/..ayaaabb/...aabbb/....bbb/.....b",
                ".....bb/....ayab/...aabayb/..ayabyabb/.ybbaybbayb/.baybbaybbb/aybbaybbaybb/bbaybbaybbab/aybbaybbaybb/.baybbaybbb/.bbbaybbabb/..babbaybb/...bbbbbb/.....bb",
                "..........yyb/......b..ywab/......b.yaabb/.....bbyaabb/.....byaabb/....ayaabb/..ayaabb/yyyaabbbb/ywyaabb..bb/yyabb...bbb/bbb",
                ".....ttttt/...tttttsss/..tttssssssu/.ttssssssssuu/.tsssssssuuuu/sssssssuuuuuu/sssssuuuuuuuk/.uuuuuuuukkk/..kkkkkkkk",
                "....yy..yy/..ywwfyyfwwy/.ywfafwwfafwy/ywfaffwwffafwy/yffaffwwffaffy/.faaffwwffaaf/.faaffwwffaaf/..faafwwfaaf/...fafwwfaf/....afwwfa/....ayyya/...ayyyyyb/...bbbbbbb",
                ".a.a......a.a/araa......aara/raa..w..w..aar/.rr..k..k..rr/..raaaaaaaar/.aayyyyyaaaaar/rraaaaaaaaaar/.rraaaaaaaar/rr.rrrrrrrr.rr/..rr..rr..rr/.rr........rr",
                ".a.a.....a.a/araa.....aara/raaa.....aaar/.rr..w.w..rr/..ra.k.k.ar/..raaaaaar/..rayayyaar/.rrraaaarr/..rrryarr/....raar/....ryar/....raar/...aarrraa/..rraaraaarr",
                "....wwww/...wwffww/..wwffffww/.wwffafffw/.wfffaafff/.wfffffffaa/..fffffaaa/...aaaaaa",
                "...rraaa/..rawwwwa/.rawffwwwa/rawwwwfffa/aaawffffaa/.aafffaaa/..aaaaaa/..fff.fff",
                "...aaaaaa/..affwwffa/.afwwffwwfa/afwwfaaawfa/afwfa...afa/afffa....a/.afffa..aa/..affaaaa/...aafaa/..aa.aa/.rr..rr",
                "....ssssss/...swwwwwwu/..swppffppwu/.swppwwffppwu/.wpfwwppffpwu/wppwwppwwpppu/wffpppwwpppuu/.ppffppppuuu/..puuuuuu"
            };
            const int width = 13*16;
            var pixels = new Color32[width*16];
            for (int n=0; n<sprites.Length; n++)
            {
                string[] rows = sprites[n].Split('/');
                int w=0;
                foreach (string row in rows) w=Max(w,row.Length);
                for (int y=0; y<rows.Length; y++)
                for (int x=0; x<rows[y].Length; x++)
                {
                    int ink=palette.IndexOf(rows[y][x]);
                    if (ink==0) continue;
                    int at = n*16 + (16-w)/2 + x + width*(15-(16-rows.Length)/2-y);
                    pixels[at]=colors[ink];
                    if (n>0) pixels[at-width]=new Color32(11,30,41,255);
                }
            }
            return Pixels(width,16,pixels);
        }
    }
}
