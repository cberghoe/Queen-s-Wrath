using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace QueensWrath.Content.Effects
{
    public enum QueenParticleType { Spark, Ring, Flare }

    public struct QueenParticle
    {
        public QueenParticleType Type;
        public Vector2 Position;
        public Vector2 Velocity;
        public Color Color;
        public float Scale;
        public float EndScale;
        public float Thickness;
        public float Rotation;
        public float RotSpeed;
        public int Time;
        public int MaxLife;
    }

    public class QueenParticleSystem : ModSystem
    {
        private static readonly List<QueenParticle> Particles = new(256);

        public override void Load()
        {
            if (!Main.dedServ)
                On_Main.DrawDust += DrawParticlesHook;
        }

        public override void Unload()
        {
            if (!Main.dedServ)
                On_Main.DrawDust -= DrawParticlesHook;
            Particles.Clear();
        }

        public override void PostUpdateEverything()
        {
            if (Main.dedServ) return;

            for (int i = Particles.Count - 1; i >= 0; i--)
            {
                QueenParticle p = Particles[i];
                p.Time++;
                if (p.Time >= p.MaxLife)
                {
                    Particles.RemoveAt(i);
                    continue;
                }

                p.Position += p.Velocity;
                if (p.Type == QueenParticleType.Spark)
                {
                    p.Velocity *= 0.94f;
                    if (p.Velocity.LengthSquared() > 0.05f)
                        p.Rotation = p.Velocity.ToRotation();
                }
                else
                {
                    p.Rotation += p.RotSpeed;
                }

                Particles[i] = p;
            }
        }

        private static void DrawParticlesHook(On_Main.orig_DrawDust orig, Main self)
        {
            orig(self);

            if (Main.dedServ || Particles.Count == 0) return;

            Texture2D pixel = TextureAssets.MagicPixel.Value;
            Texture2D tear = TextureAssets.Extra[ExtrasID.SharpTears].Value;
            if (pixel == null || tear == null) return;

            SpriteBatch spriteBatch = Main.spriteBatch;
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);

            Vector2 tearOrigin = new Vector2(tear.Width * 0.5f, tear.Height * 0.5f);

            for (int i = 0; i < Particles.Count; i++)
            {
                QueenParticle p = Particles[i];
                float progress = (float)p.Time / p.MaxLife;
                float fade = MathF.Sin(progress * MathF.PI);
                Vector2 drawPos = p.Position - Main.screenPosition;

                switch (p.Type)
                {
                    case QueenParticleType.Spark:
                        {
                            float lenScale = p.Scale * MathHelper.Lerp(1.2f, 0.25f, progress);
                            float widthScale = p.Scale * 0.35f * (1f - progress);
                            spriteBatch.Draw(tear, drawPos, null, p.Color * (1f - progress), p.Rotation + MathHelper.PiOver2, tearOrigin, new Vector2(widthScale, lenScale), SpriteEffects.None, 0f);
                        }
                        break;

                    case QueenParticleType.Flare:
                        {
                            float s = p.Scale * fade;
                            Color c = p.Color * fade;
                            spriteBatch.Draw(tear, drawPos, null, c, p.Rotation, tearOrigin, new Vector2(s * 0.35f, s * 1.6f), SpriteEffects.None, 0f);
                            spriteBatch.Draw(tear, drawPos, null, c, p.Rotation + MathHelper.PiOver2, tearOrigin, new Vector2(s * 0.35f, s * 1.6f), SpriteEffects.None, 0f);
                            spriteBatch.Draw(tear, drawPos, null, Color.White * (fade * 0.7f), p.Rotation, tearOrigin, s * 0.45f, SpriteEffects.None, 0f);
                        }
                        break;

                    case QueenParticleType.Ring:
                        {
                            float radius = MathHelper.Lerp(p.Scale, p.EndScale, 1f - MathF.Pow(1f - progress, 2.5f));
                            float alpha = MathF.Pow(1f - progress, 1.5f);
                            DrawRing(spriteBatch, pixel, drawPos, radius, p.Thickness * (1f - progress * 0.5f), p.Color * alpha, 36);
                        }
                        break;
                }
            }

            spriteBatch.End();
        }

        // Procedural ring helper
        public static void DrawRing(SpriteBatch spriteBatch, Texture2D pixel, Vector2 center, float radius, float thickness, Color color, int segments = 32)
        {
            if (radius <= 1f || thickness <= 0.1f) return;

            float step = MathHelper.TwoPi / segments;
            Vector2 origin = new Vector2(0f, 0.5f);
            Vector2 prev = center + new Vector2(radius, 0f);

            for (int i = 1; i <= segments; i++)
            {
                float angle = i * step;
                Vector2 next = center + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
                Vector2 diff = next - prev;
                float len = diff.Length();
                spriteBatch.Draw(pixel, prev, new Rectangle(0, 0, 1, 1), color, diff.ToRotation(), origin, new Vector2(len + 1f, thickness), SpriteEffects.None, 0f);
                prev = next;
            }
        }

        // Spawn helpers
        public static void SpawnSpark(Vector2 pos, Vector2 vel, Color color, float scale = 1f, int maxLife = 24)
        {
            if (Main.dedServ || Particles.Count >= 250) return;
            Particles.Add(new QueenParticle
            {
                Type = QueenParticleType.Spark,
                Position = pos,
                Velocity = vel,
                Color = color,
                Scale = scale,
                Rotation = vel.ToRotation(),
                MaxLife = maxLife
            });
        }

        public static void SpawnRing(Vector2 pos, Color color, float startRadius, float endRadius, int maxLife = 24, float thickness = 4f)
        {
            if (Main.dedServ || Particles.Count >= 250) return;
            Particles.Add(new QueenParticle
            {
                Type = QueenParticleType.Ring,
                Position = pos,
                Color = color,
                Scale = startRadius,
                EndScale = endRadius,
                Thickness = thickness,
                MaxLife = maxLife
            });
        }

        public static void SpawnFlare(Vector2 pos, Color color, float scale = 1f, int maxLife = 22, float rotSpeed = 0.06f)
        {
            if (Main.dedServ || Particles.Count >= 250) return;
            Particles.Add(new QueenParticle
            {
                Type = QueenParticleType.Flare,
                Position = pos,
                Color = color,
                Scale = scale,
                RotSpeed = rotSpeed,
                MaxLife = maxLife
            });
        }
    }
}
