using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;
using QueensWrath.Content.Effects;

namespace QueensWrath.Content.Projectiles
{
	public class QueenBishop : ModProjectile
	{
		public override void SetStaticDefaults()
		{
			ProjectileID.Sets.TrailCacheLength[Type] = 6;
			ProjectileID.Sets.TrailingMode[Type] = 0;
		}

		public override void SetDefaults()
		{
			Projectile.width = 36;
			Projectile.height = 52;
			Projectile.scale = 3f;
			Projectile.hostile = true;
			Projectile.friendly = false;
			Projectile.penetrate = 5;
			Projectile.timeLeft = 360;
			Projectile.alpha = 0;
			Projectile.light = 0.35f;
			Projectile.ignoreWater = true;
			Projectile.tileCollide = false;
		}

		public override void AI()
		{
			Projectile.rotation = 0f;

			if (!Main.dedServ && Main.rand.NextBool(2))
			{
				Dust d = Dust.NewDustPerfect(
					Projectile.Center + Main.rand.NextVector2Circular(14f, 14f),
					DustID.Enchanted_Pink,
					-Projectile.velocity * 0.1f,
					100,
					Color.White,
					1.3f
				);
				d.noGravity = true;
				QueenParticleSystem.SpawnSpark(Projectile.Center + Main.rand.NextVector2Circular(12f, 12f), -Projectile.velocity * 0.14f, new Color(220, 140, 255), 0.95f, 14);
			}
		}

		public override void OnKill(int timeLeft)
		{
			if (!Main.dedServ)
			{
				Collision.HitTiles(Projectile.position + Projectile.velocity, Projectile.velocity, Projectile.width, Projectile.height);
				SoundEngine.PlaySound(SoundID.Item10, Projectile.position);
			}
		}

		public override bool PreDraw(ref Color lightColor)
		{
			Texture2D texture = TextureAssets.Projectile[Type].Value;
			Vector2 origin = texture.Size() / 2f;

			// Afterimage trail
			for (int i = Projectile.oldPos.Length - 1; i > 0; i--)
			{
				if (Projectile.oldPos[i] == Vector2.Zero) continue;
				float factor = (float)(Projectile.oldPos.Length - i) / Projectile.oldPos.Length;
				Vector2 oldDrawPos = Projectile.oldPos[i] + Projectile.Size * 0.5f - Main.screenPosition;
				Color trailColor = new Color(220, 140, 255, 0) * (factor * 0.45f);
				Main.EntitySpriteDraw(texture, oldDrawPos, null, trailColor, Projectile.rotation, origin, Projectile.scale * MathHelper.Lerp(0.75f, 1f, factor), SpriteEffects.None, 0);
			}

			Vector2 drawPos = Projectile.Center - Main.screenPosition;
			Main.EntitySpriteDraw(texture, drawPos, null, Projectile.GetAlpha(lightColor), Projectile.rotation, origin, Projectile.scale, SpriteEffects.None, 0);
			return false;
		}
	}
}
