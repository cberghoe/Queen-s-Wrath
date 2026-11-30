using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Graphics.Effects;
using Terraria.ID;
using Terraria.ModLoader;
using QueensWrath.Content.NPCs;

namespace QueensWrath.Content.Effects
{
    public class QueenArenaSkySystem : ModSystem
    {
        public override void Load()
        {
            if (!Main.dedServ)
            {
                SkyManager.Instance["QueensWrath:QueenArenaSky"] = new QueenArenaSky();
            }
        }
    }

    public class QueenArenaSceneEffect : ModSceneEffect
    {
        public override SceneEffectPriority Priority => SceneEffectPriority.BossHigh;

        public override bool IsSceneEffectActive(Player player)
        {
            return NPC.AnyNPCs(ModContent.NPCType<QueenPiece>());
        }

        public override void SpecialVisuals(Player player, bool isActive)
        {
            if (Main.dedServ) return;

            const string skyKey = "QueensWrath:QueenArenaSky";
            if (SkyManager.Instance[skyKey] == null) return;

            if (isActive)
                SkyManager.Instance.Activate(skyKey, player.Center);
            else
                SkyManager.Instance.Deactivate(skyKey);
        }
    }

    public class QueenArenaSky : CustomSky
    {
        private bool isActive;
        private float intensity;
        private float phase2Blend;
        private float skyTimer;

        public override void Update(GameTime gameTime)
        {
            skyTimer += 0.02f;
            intensity = Math.Clamp(intensity + (isActive ? 0.03f : -0.03f), 0f, 1f);

            bool p2 = false;
            int queenType = ModContent.NPCType<QueenPiece>();
            for (int i = 0; i < Main.maxNPCs; i++)
            {
                NPC npc = Main.npc[i];
                if (npc.active && npc.type == queenType)
                {
                    p2 = npc.life <= npc.lifeMax * 0.5f;
                    break;
                }
            }

            phase2Blend = Math.Clamp(phase2Blend + (p2 ? 0.025f : -0.025f), 0f, 1f);
        }

        public override void Draw(SpriteBatch spriteBatch, float minDepth, float maxDepth)
        {
            if (intensity <= 0.01f) return;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            if (pixel == null) return;

            // Background sky layer
            if (maxDepth >= float.MaxValue && minDepth < float.MaxValue)
            {
                Color bgColor = Color.Lerp(new Color(14, 14, 24), new Color(30, 8, 26), phase2Blend);
                spriteBatch.Draw(pixel, new Rectangle(0, 0, Main.screenWidth, Main.screenHeight), bgColor * (0.72f * intensity));

                // Subtle vertical light pillars
                Texture2D tear = TextureAssets.Extra[ExtrasID.SharpTears].Value;
                if (tear != null)
                {
                    Vector2 tearOrigin = new Vector2(tear.Width * 0.5f, tear.Height * 0.5f);
                    Color pillarBase = Color.Lerp(new Color(160, 180, 230, 0), new Color(220, 90, 200, 0), phase2Blend);

                    for (int i = 0; i < 6; i++)
                    {
                        float xNorm = ((i * 0.19f + skyTimer * 0.04f) % 1.1f) - 0.05f;
                        float x = xNorm * Main.screenWidth;
                        float pulse = 0.5f + 0.5f * MathF.Sin(skyTimer * 1.5f + i * 1.7f);
                        Color pillarColor = pillarBase * (0.12f * pulse * intensity);
                        spriteBatch.Draw(tear, new Vector2(x, Main.screenHeight * 0.45f), null, pillarColor, 0f, tearOrigin, new Vector2(1.4f, 14f), SpriteEffects.None, 0f);
                    }
                }

                // Scrolling perspective chessboard horizon
                DrawChessboardHorizon(spriteBatch, pixel);
            }
        }

        private void DrawChessboardHorizon(SpriteBatch spriteBatch, Texture2D pixel)
        {
            const int cols = 18;
            const int rows = 5;
            float horizonY = Main.screenHeight * 0.68f;
            float boardHeight = Main.screenHeight - horizonY;
            float scrollX = (Main.screenPosition.X * 0.08f + skyTimer * 25f) % 120f;

            Color lightTile = Color.Lerp(new Color(190, 200, 235), new Color(235, 110, 210), phase2Blend);
            Color darkTile = new Color(18, 16, 30);

            for (int r = 0; r < rows; r++)
            {
                float t0 = (float)r / rows;
                float t1 = (float)(r + 1) / rows;
                float y0 = horizonY + MathF.Pow(t0, 1.4f) * boardHeight;
                float y1 = horizonY + MathF.Pow(t1, 1.4f) * boardHeight;
                int rowH = Math.Max(1, (int)(y1 - y0));

                float tileW = MathHelper.Lerp(64f, 140f, t0);
                float rowAlpha = MathHelper.Lerp(0.03f, 0.16f, t0) * intensity;

                for (int c = -2; c < cols; c++)
                {
                    bool isLight = ((c + r) & 1) == 0;
                    float x = c * tileW - (scrollX * (tileW / 120f));
                    Color tileColor = (isLight ? lightTile : darkTile) * rowAlpha;
                    spriteBatch.Draw(pixel, new Rectangle((int)x, (int)y0, (int)tileW + 1, rowH + 1), tileColor);
                }
            }
        }

        public override float GetCloudAlpha() => 1f - intensity * 0.7f;
        public override void Activate(Vector2 position, params object[] args) => isActive = true;
        public override void Deactivate(params object[] args) => isActive = false;
        public override void Reset() => isActive = false;
        public override bool IsActive() => isActive || intensity > 0f;

        public override Color OnTileColor(Color inColor)
        {
            Color tint = Color.Lerp(new Color(200, 205, 225), new Color(220, 175, 215), phase2Blend);
            return Color.Lerp(inColor, inColor.MultiplyRGB(tint), intensity * 0.45f);
        }
    }
}
