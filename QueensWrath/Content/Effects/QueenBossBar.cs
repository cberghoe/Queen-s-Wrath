using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.ModLoader;

namespace QueensWrath.Content.Effects
{
    public class QueenBossBar : ModBossBar
    {
        private static Asset<Texture2D> queenIconTex;

        public override void Load()
        {
            queenIconTex = ModContent.Request<Texture2D>("QueensWrath/Content/Projectiles/QueenChessPiece");
        }

        public override void Unload()
        {
            queenIconTex = null;
        }

        public override Asset<Texture2D> GetIconTexture(ref Rectangle? iconFrame)
        {
            return queenIconTex;
        }

        public override bool PreDraw(SpriteBatch spriteBatch, NPC npc, ref BossBarDrawParams drawParams)
        {
            Texture2D pixel = TextureAssets.MagicPixel.Value;
            if (pixel == null) return true;

            float lifePercent = Math.Clamp(drawParams.Life / Math.Max(1f, drawParams.LifeMax), 0f, 1f);
            bool isPhase2 = lifePercent <= 0.5f;

            const int barWidth = 460;
            const int barHeight = 20;
            Vector2 topLeft = drawParams.BarCenter - new Vector2(barWidth * 0.5f, barHeight * 0.5f);

            // Outer glow & obsidian border
            Color borderColor = isPhase2 ? new Color(210, 80, 190) : new Color(195, 205, 230);
            spriteBatch.Draw(pixel, new Rectangle((int)topLeft.X - 4, (int)topLeft.Y - 4, barWidth + 8, barHeight + 8), borderColor * 0.3f);
            spriteBatch.Draw(pixel, new Rectangle((int)topLeft.X - 2, (int)topLeft.Y - 2, barWidth + 4, barHeight + 4), new Color(16, 14, 24));

            // Background track
            spriteBatch.Draw(pixel, new Rectangle((int)topLeft.X, (int)topLeft.Y, barWidth, barHeight), new Color(28, 24, 40));

            // HP fill
            int fillWidth = (int)(barWidth * lifePercent);
            if (fillWidth > 0)
            {
                Color fillPrimary = isPhase2 ? new Color(215, 65, 175) : new Color(215, 220, 240);
                Color fillHighlight = isPhase2 ? new Color(255, 165, 240) : Color.White;

                spriteBatch.Draw(pixel, new Rectangle((int)topLeft.X, (int)topLeft.Y, fillWidth, barHeight), fillPrimary);
                spriteBatch.Draw(pixel, new Rectangle((int)topLeft.X, (int)topLeft.Y, fillWidth, 5), fillHighlight * 0.55f);

                // Animated shimmer sweep
                float shimmerX = (float)((Main.GameUpdateCount * 4.5f) % (fillWidth + 60)) - 30f;
                if (shimmerX >= 0f && shimmerX < fillWidth - 8)
                {
                    spriteBatch.Draw(pixel, new Rectangle((int)(topLeft.X + shimmerX), (int)topLeft.Y, 12, barHeight), Color.White * 0.35f);
                }
            }

            // 50% Phase 2 threshold marker
            int midX = (int)(topLeft.X + barWidth * 0.5f);
            spriteBatch.Draw(pixel, new Rectangle(midX - 1, (int)topLeft.Y - 3, 2, barHeight + 6), Color.Gold * 0.85f);

            // Chess queen icon on the left
            if (queenIconTex != null && queenIconTex.IsLoaded)
            {
                Texture2D icon = queenIconTex.Value;
                Vector2 iconPos = new Vector2(topLeft.X - 22f, drawParams.BarCenter.Y);
                float iconScale = 34f / icon.Height;
                spriteBatch.Draw(icon, iconPos, null, Color.White, 0f, icon.Size() * 0.5f, iconScale, SpriteEffects.None, 0f);
            }

            // HP text
            if (drawParams.ShowText)
            {
                string hpText = $"{(int)drawParams.Life} / {(int)drawParams.LifeMax}";
                Utils.DrawBorderString(spriteBatch, hpText, drawParams.BarCenter + drawParams.TextOffset, Color.White, 0.9f, 0.5f, 0.5f);
            }

            return false;
        }
    }
}
