using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System;
using Terraria;
using Terraria.Audio;
using Terraria.GameContent;
using Terraria.ID;
using Terraria.ModLoader;

namespace QueensWrath.Content.Projectiles
{
	public class QueenBishop : ModProjectile
	{

		public override void SetDefaults() {
			Projectile.width = 36;
			Projectile.height = 52; 
            Projectile.scale = 3f; 
			Projectile.hostile = true;
			Projectile.friendly = false;
			Projectile.penetrate = 5; 
			Projectile.timeLeft = 360; 
			Projectile.alpha = 0; 
			Projectile.light = 0.1f; 
			Projectile.ignoreWater = true; 
			Projectile.tileCollide = false; 
		}

        public override void AI() {
            Projectile.rotation = 0f; // set rotation of every projectile to be upright
        }

		public override void OnKill(int timeLeft) {
			Collision.HitTiles(Projectile.position + Projectile.velocity, Projectile.velocity, Projectile.width, Projectile.height);
			SoundEngine.PlaySound(SoundID.Item10, Projectile.position);
		}

		// Center sprite within hitbox
		public override bool PreDraw(ref Color lightColor)
		{
    		Texture2D texture = TextureAssets.Projectile[Type].Value;
    		Vector2 origin = texture.Size() / 2f;
    		Vector2 drawPos = Projectile.Center - Main.screenPosition;

    		Main.EntitySpriteDraw(
       			texture,
        		drawPos,
        		null,
        		Projectile.GetAlpha(lightColor),
        		Projectile.rotation,
        		origin,
        		Projectile.scale,
        		SpriteEffects.None,
        		0
    		);

    		return false; // Skip vanilla drawing
		}
	}
}
