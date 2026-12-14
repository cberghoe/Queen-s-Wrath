using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace QueensWrath.Content.Items
{

	public class RookRectifier : ModItem
	{
		public override void SetDefaults() {
			Item.width = 26;
			Item.height = 42;
			Item.useStyle = ItemUseStyleID.Shoot;
			Item.useTime = 10;
			Item.useAnimation = 10;
			Item.autoReuse = true;
			Item.DamageType = DamageClass.Ranged;
            Item.noMelee = true; 
			Item.damage = 250;
			Item.knockBack = 6;
			Item.crit = 6;
			Item.value = Item.buyPrice(gold: 5);
			Item.rare = ItemRarityID.Pink;
			Item.UseSound = SoundID.Item70;
			Item.shoot = ModContent.ProjectileType<Projectiles.RookProjectile>(); 
			Item.shootSpeed = 8f; 
            //Item.useAmmo = AmmoID.Bullet;

		}

		public override bool Shoot(Player player, EntitySource_ItemUse_WithAmmo source, Vector2 position, Vector2 velocity, int type, int damage, float knockback) {
			Vector2 target = Main.MouseWorld;

			// Spawn Rook from any random 360-degree angle around the cursor
			float angle = Main.rand.NextFloat(MathHelper.TwoPi);
			Vector2 dir = angle.ToRotationVector2();
			Vector2 spawnPos = target - dir * 560f;
			Vector2 heading = dir * 40f;

			Projectile.NewProjectile(source, spawnPos, heading, type, damage * 2, knockback, player.whoAmI, 0f, 0f);
			return false;
		}

		public override void AddRecipes() 
        {
			Recipe recipe = CreateRecipe();
				recipe.AddIngredient(ItemID.StoneBlock, 10);
				recipe.AddTile(TileID.WorkBenches);
				recipe.Register();
		}
	}
}
