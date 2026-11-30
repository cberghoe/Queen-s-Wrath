using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using ReLogic.Content;
using Terraria;
using Terraria.Audio;
using Terraria.DataStructures;
using Terraria.GameContent;
using Terraria.GameContent.ItemDropRules;
using Terraria.Graphics.CameraModifiers;
using Terraria.ID;
using Terraria.ModLoader;
using QueensWrath.Content.Effects;
using QueensWrath.Content.Items;
using QueensWrath.Content.Projectiles;

namespace QueensWrath.Content.NPCs
{
    public enum ChessPieceType { Bishop, Knight, Queen, Rook }

    public enum QueenAttackState { Idle, SpinningWheel, PieceAscending, PieceAttacking, PieceReturning }

    public class QueenPiece : ModNPC
    {
        public override string Texture => "QueensWrath/Content/NPCs/QueenPiece";

        // Halo settings
        private const int HaloPieceCount = 8;
        private const float RadiusX = 150f;
        private const float RadiusY = 50f;
        private const float TiltAngle = -0.12f;
        private const float HaloPieceHeight = 44f;
        private const float ElevatedPieceHeight = 115f;

        // Timings
        public const int AttackCooldownP1Ticks = 70;
        public const int AttackCooldownP2Ticks = 38;
        public const int SpinDurationP1Ticks = 58;
        public const int SpinDurationP2Ticks = 36;
        public const int AscendDurationP1Ticks = 35;
        public const int AscendDurationP2Ticks = 24;
        public const int DefaultAttackDurationTicks = 360;
        public const int QueenAttackDurationTicks = 560;
        public const int ReturnDurationTicks = 22;

        private static readonly ChessPieceType[] HaloPieceSlots =
        {
            ChessPieceType.Bishop, ChessPieceType.Knight, ChessPieceType.Queen, ChessPieceType.Rook,
            ChessPieceType.Bishop, ChessPieceType.Knight, ChessPieceType.Queen, ChessPieceType.Rook
        };

        // Knight attack state
        private static readonly Vector2[] KnightOffsets =
        {
            new Vector2( 2f,  1f), new Vector2( 2f, -1f),
            new Vector2(-2f,  1f), new Vector2(-2f, -1f),
            new Vector2( 1f,  2f), new Vector2( 1f, -2f),
            new Vector2(-1f,  2f), new Vector2(-1f, -2f)
        };

        private int knightStep;
        private int knightStepTimer;
        private int knightDashCount;
        private Vector2 knightCornerPos;
        private Vector2 knightEndPos;

        // Bishop attack state
        private int bishopTelegraphDuration;
        private Vector2 bishopAimPos;
        private bool bishopSecondWaveFired;

        // Rook attack state
        private int rookSide;
        private Vector2 rookAnchorPos;
        private bool rookSecondWaveStarted;
        private int rookSecondWaveTimer;

        // Queen asterisk attack state
        private const int AsteriskTrailLength = 16;

        private struct AsteriskPiece
        {
            public bool IsBishop;
            public Vector2 Direction;
            public float Length;
            public Vector2 CurrentPos;
            public Vector2 EndPos;
            public Vector2[] Trail;
            public int TrailCount;
        }

        private AsteriskPiece[] queenAsteriskPieces;
        private Vector2 queenAttackCenter;
        private int queenBeamHitCooldown;

        // Textures
        private static Asset<Texture2D> texBishop;
        private static Asset<Texture2D> texKnight;
        private static Asset<Texture2D> texRook;
        private static Asset<Texture2D> texQueen;
        private static Asset<Texture2D> glowTexture;

        // Timers & phase state
        private float animTimer;
        private float haloOrbitTimer;
        private float spinAngleOffset;
        private float lastTickAngle;
        private int attackCooldownTimer = 45;
        private bool isPhase2;
        private int comboRemaining;

        // Network sync
        public QueenAttackState CurrentState
        {
            get => (QueenAttackState)(int)NPC.ai[0];
            set => NPC.ai[0] = (float)value;
        }

        public ref float StateTimer => ref NPC.ai[1];

        public ChessPieceType SelectedPiece
        {
            get => (ChessPieceType)(int)NPC.ai[2];
            set => NPC.ai[2] = (float)value;
        }

        public int SelectedHaloIndex
        {
            get => (int)NPC.ai[3];
            set => NPC.ai[3] = value;
        }

        public int AttackTimer { get; private set; }

        private int CurrentSpinDuration => isPhase2 ? SpinDurationP2Ticks : SpinDurationP1Ticks;
        private int CurrentAscendDuration => isPhase2 ? AscendDurationP2Ticks : AscendDurationP1Ticks;

        // Asset loading
        public override void Load()
        {
            texBishop = ModContent.Request<Texture2D>("QueensWrath/Content/Projectiles/BishopPiece");
            texKnight = ModContent.Request<Texture2D>("QueensWrath/Content/Projectiles/Minions/White_knight");
            texRook = ModContent.Request<Texture2D>("QueensWrath/Content/Projectiles/RookProjectile");
            texQueen = ModContent.Request<Texture2D>("QueensWrath/Content/Projectiles/QueenChessPiece");
            glowTexture = TextureAssets.Extra[ExtrasID.SharpTears];
        }

        public override void Unload()
        {
            texBishop = null;
            texKnight = null;
            texRook = null;
            texQueen = null;
            glowTexture = null;
        }

        // Static defaults
        public override void SetStaticDefaults()
        {
            NPCID.Sets.BossBestiaryPriority.Add(Type);
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Poisoned] = true;
            NPCID.Sets.SpecificDebuffImmunity[Type][BuffID.Confused] = true;
            NPCID.Sets.TrailCacheLength[Type] = 8;
            NPCID.Sets.TrailingMode[Type] = 0;
        }

        // NPC defaults (Post-Moon Lord tier)
        public override void SetDefaults()
        {
            NPC.width = 110;
            NPC.height = 208;
            NPC.damage = 200;
            NPC.defense = 50;
            NPC.lifeMax = 250000;
            NPC.value = 1000000f;
            NPC.knockBackResist = 0f;
            NPC.boss = true;
            NPC.BossBar = ModContent.GetInstance<QueenBossBar>();
            Music = MusicID.QueenSlime;
            NPC.aiStyle = -1;
            NPC.noGravity = true;
            NPC.noTileCollide = true;
            NPC.netAlways = true;
        }

        // Loot table
        public override void ModifyNPCLoot(NPCLoot npcLoot)
        {
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<BishopStaff>(), 1));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<SiegeBastion>(), 1));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<RookRectifier>(), 1));
            npcLoot.Add(ItemDropRule.Common(ModContent.ItemType<NightOfKnightsItem>(), 1));
        }

        // AI update
        public override void AI()
        {
            animTimer += isPhase2 ? 0.048f : 0.035f;

            // Target tracking
            if (NPC.target < 0 || NPC.target >= Main.maxPlayers || Main.player[NPC.target].dead || !Main.player[NPC.target].active)
                NPC.TargetClosest(true);

            Player target = Main.player[NPC.target];
            if (target.dead || !target.active)
            {
                NPC.velocity.Y -= 0.4f;
                NPC.EncourageDespawn(10);
                return;
            }

            // Phase 2 transition at 50% HP
            if (!isPhase2 && NPC.life <= NPC.lifeMax * 0.5f)
            {
                TriggerPhase2();
            }

            // Increased defense while selecting/ascending piece
            NPC.defense = (CurrentState == QueenAttackState.SpinningWheel || CurrentState == QueenAttackState.PieceAscending)
                ? 90
                : (isPhase2 ? 60 : 50);

            UpdateMovement(target);
            UpdateHaloOrbit();
            UpdateAttackStateMachine(target);

            // Ambient chess dust
            if (!Main.dedServ && Main.rand.NextBool(isPhase2 ? 2 : 4))
            {
                Vector2 dustPos = NPC.position + new Vector2(Main.rand.NextFloat(NPC.width), Main.rand.NextFloat(NPC.height));
                int dustType = isPhase2 ? DustID.Enchanted_Pink : DustID.Smoke;
                Dust.NewDustPerfect(dustPos, dustType, new Vector2(0f, -0.8f), 120, Color.White, 0.9f).noGravity = true;
            }
        }

        // Phase 2 transition
        private void TriggerPhase2()
        {
            isPhase2 = true;
            NPC.netUpdate = true;

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Roar with { Volume = 1.0f, Pitch = 0.1f }, NPC.Center);
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 1.0f, Pitch = -0.2f }, NPC.Center);

                for (int i = 0; i < 45; i++)
                {
                    Vector2 vel = Main.rand.NextVector2Circular(10f, 10f);
                    Dust.NewDustPerfect(NPC.Center, DustID.Enchanted_Pink, vel, 100, Color.White, 1.7f).noGravity = true;
                }

                // Calamity-style phase transition shockwaves & camera punch
                Main.instance.CameraModifiers.Add(new PunchCameraModifier(NPC.Center, Main.rand.NextVector2CircularEdge(1f, 1f), 14f, 6f, 25, 2500f));
                QueenParticleSystem.SpawnRing(NPC.Center, new Color(255, 110, 220), 20f, 340f, 32, 8f);
                QueenParticleSystem.SpawnRing(NPC.Center, Color.White, 10f, 220f, 24, 5f);
                QueenParticleSystem.SpawnFlare(NPC.Center, new Color(255, 130, 230), 2.4f, 32, 0.08f);
                for (int i = 0; i < 24; i++)
                {
                    float a = i * (MathHelper.TwoPi / 24f);
                    QueenParticleSystem.SpawnSpark(NPC.Center, a.ToRotationVector2() * Main.rand.NextFloat(8f, 16f), new Color(255, 120, 230), 1.4f, 28);
                }
            }
        }

        // Empress of Light inspired flight AI
        private void UpdateMovement(Player target)
        {
            if (CurrentState == QueenAttackState.PieceAttacking && SelectedPiece == ChessPieceType.Knight)
            {
                NPC.spriteDirection = NPC.velocity.X != 0f
                    ? Math.Sign(NPC.velocity.X)
                    : (target.Center.X >= NPC.Center.X ? 1 : -1);
                NPC.rotation = NPC.velocity.X * 0.015f;
                return;
            }

            Vector2 targetPos;
            float maxSpeed;
            float lerpFactor;

            if (CurrentState == QueenAttackState.Idle || CurrentState == QueenAttackState.PieceReturning)
            {
                // Sweeping figure-8 arcs across both sides of the predicted player position
                Vector2 predictedCenter = target.Center + target.velocity * 12f;
                float swoopX = MathF.Sin(animTimer * 0.85f) * 380f;
                float swoopY = -200f + MathF.Sin(animTimer * 1.7f) * 85f;
                targetPos = predictedCenter + new Vector2(swoopX, swoopY);

                float dist = Vector2.Distance(NPC.Center, targetPos);
                bool farAway = dist > 550f;
                maxSpeed = farAway ? (isPhase2 ? 26f : 22f) : (isPhase2 ? 17f : 13.5f);
                lerpFactor = farAway ? 0.14f : 0.085f;
            }
            else
            {
                // Graceful diagonal vantage hover while spinning wheel or executing non-dash attacks
                float sideX = (NPC.Center.X >= target.Center.X) ? 320f : -320f;
                float waveY = MathF.Sin(animTimer * 1.6f) * 28f;
                targetPos = target.Center + new Vector2(sideX, -175f + waveY);

                maxSpeed = isPhase2 ? 14f : 11f;
                if (CurrentState == QueenAttackState.SpinningWheel)
                    maxSpeed *= 0.7f;
                lerpFactor = 0.09f;
            }

            Vector2 toTarget = targetPos - NPC.Center;
            float distance = toTarget.Length();

            if (distance > 24f)
            {
                Vector2 desiredVel = Vector2.Normalize(toTarget) * MathF.Min(distance * 0.1f, maxSpeed);
                NPC.velocity = Vector2.Lerp(NPC.velocity, desiredVel, lerpFactor);
            }
            else
            {
                NPC.velocity *= 0.90f;
            }

            NPC.rotation = MathHelper.Clamp(NPC.velocity.X * 0.022f, -0.22f, 0.22f);
            NPC.spriteDirection = target.Center.X >= NPC.Center.X ? 1 : -1;
        }

        // Halo rotation
        private void UpdateHaloOrbit()
        {
            if (CurrentState == QueenAttackState.SpinningWheel)
            {
                float spinProgress = Math.Clamp(StateTimer / CurrentSpinDuration, 0f, 1f);
                spinAngleOffset += MathHelper.Lerp(0.45f, 0.04f, MathF.Pow(spinProgress, 2.2f));

                float tickInterval = MathHelper.TwoPi / HaloPieceCount;
                if (MathF.Abs(spinAngleOffset - lastTickAngle) >= tickInterval)
                {
                    lastTickAngle = spinAngleOffset;
                    if (!Main.dedServ)
                        SoundEngine.PlaySound(SoundID.MenuTick with { Volume = 0.55f, Pitch = MathHelper.Lerp(0.25f, -0.15f, spinProgress) }, NPC.Center);
                }
            }
            else
            {
                haloOrbitTimer += isPhase2 ? 0.036f : 0.025f;
            }
        }

        private int GetCurrentAttackDuration() => SelectedPiece == ChessPieceType.Queen
            ? QueenAttackDurationTicks
            : DefaultAttackDurationTicks;

        // Attack state machine
        private void UpdateAttackStateMachine(Player target)
        {
            StateTimer++;

            switch (CurrentState)
            {
                case QueenAttackState.Idle:
                    if (--attackCooldownTimer <= 0)
                        TriggerPieceRouletteAttack();
                    break;

                case QueenAttackState.SpinningWheel:
                    if (!Main.dedServ && Main.rand.NextBool(2))
                    {
                        Vector2 p = GetHaloPiecePositionRaw(Main.rand.NextFloat(MathHelper.TwoPi));
                        Dust.NewDustPerfect(p, isPhase2 ? DustID.Enchanted_Pink : DustID.SilverCoin, Main.rand.NextVector2Circular(1.8f, 1.8f), 100, Color.White, 1.2f).noGravity = true;
                    }

                    if (StateTimer >= CurrentSpinDuration)
                    {
                        CurrentState = QueenAttackState.PieceAscending;
                        StateTimer = 0f;
                        NPC.netUpdate = true;
                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.95f, Pitch = 0.2f }, NPC.Center);
                            Vector2 slotPos = GetHaloPiecePosition(SelectedHaloIndex);
                            Color selColor = isPhase2 ? new Color(255, 130, 230) : new Color(210, 225, 255);
                            QueenParticleSystem.SpawnRing(slotPos, selColor, 8f, 65f, 18, 3.5f);
                            QueenParticleSystem.SpawnFlare(slotPos, selColor, 1.3f, 20);
                        }
                    }
                    break;

                case QueenAttackState.PieceAscending:
                    if (!Main.dedServ)
                    {
                        Vector2 overheadPos = GetActivePieceWorldPosition();
                        Dust.NewDustPerfect(overheadPos + Main.rand.NextVector2Circular(18f, 18f), DustID.Enchanted_Pink, new Vector2(0f, -2f), 120, Color.White, 1.3f).noGravity = true;
                    }

                    if (StateTimer >= CurrentAscendDuration)
                    {
                        CurrentState = QueenAttackState.PieceAttacking;
                        StateTimer = 0f;
                        AttackTimer = 0;
                        NPC.netUpdate = true;
                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(SoundID.Item105 with { Volume = 0.9f, Pitch = 0.25f }, NPC.Center);
                            Vector2 topPos = GetActivePieceWorldPosition();
                            Color actColor = isPhase2 ? new Color(255, 120, 220) : Color.White;
                            QueenParticleSystem.SpawnRing(topPos, actColor, 15f, 110f, 20, 4.5f);
                            QueenParticleSystem.SpawnFlare(topPos, actColor, 1.8f, 22);
                        }
                    }
                    break;

                case QueenAttackState.PieceAttacking:
                    AttackTimer++;
                    UpdatePieceAttack(target);
                    if (AttackTimer >= GetCurrentAttackDuration())
                        EndPieceAttack();
                    break;

                case QueenAttackState.PieceReturning:
                    if (StateTimer >= ReturnDurationTicks)
                    {
                        CurrentState = QueenAttackState.Idle;
                        StateTimer = 0f;
                        attackCooldownTimer = isPhase2 ? AttackCooldownP2Ticks : AttackCooldownP1Ticks;
                        NPC.netUpdate = true;
                    }
                    break;
            }
        }

        // Trigger roulette
        public void TriggerPieceRouletteAttack(ChessPieceType? forcedPiece = null)
        {
            if (CurrentState != QueenAttackState.Idle)
                return;

            CurrentState = QueenAttackState.SpinningWheel;
            StateTimer = 0f;
            spinAngleOffset = 0f;
            lastTickAngle = 0f;
            comboRemaining = isPhase2 ? 1 : 0; // 2-piece combo chains in Phase 2

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                if (forcedPiece.HasValue)
                {
                    SelectedPiece = forcedPiece.Value;
                    SelectedHaloIndex = Math.Max(0, Array.IndexOf(HaloPieceSlots, SelectedPiece));
                }
                else
                {
                    SelectedHaloIndex = Main.rand.Next(HaloPieceCount);
                    SelectedPiece = HaloPieceSlots[SelectedHaloIndex];
                }
                NPC.netUpdate = true;
            }

            if (!Main.dedServ)
                SoundEngine.PlaySound(SoundID.Item4 with { Volume = 0.85f, Pitch = -0.1f }, NPC.Center);
        }

        // End attack (chains combo in Phase 2)
        public void EndPieceAttack()
        {
            knightStep = 0;
            knightStepTimer = 0;
            knightDashCount = 0;
            queenAsteriskPieces = null;
            queenBeamHitCooldown = 0;
            bishopTelegraphDuration = 0;
            bishopSecondWaveFired = false;
            rookSide = 0;
            rookSecondWaveStarted = false;
            rookSecondWaveTimer = 0;

            if (CurrentState == QueenAttackState.PieceAttacking)
            {
                if (comboRemaining > 0)
                {
                    comboRemaining--;
                    if (Main.netMode != NetmodeID.MultiplayerClient)
                    {
                        ChessPieceType previous = SelectedPiece;
                        for (int attempt = 0; attempt < 6; attempt++)
                        {
                            int idx = Main.rand.Next(HaloPieceCount);
                            if (HaloPieceSlots[idx] != previous)
                            {
                                SelectedHaloIndex = idx;
                                SelectedPiece = HaloPieceSlots[idx];
                                break;
                            }
                        }
                        NPC.netUpdate = true;
                    }

                    CurrentState = QueenAttackState.PieceAscending;
                    StateTimer = 0f;
                    AttackTimer = 0;
                    if (!Main.dedServ)
                        SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.95f, Pitch = 0.4f }, NPC.Center);
                }
                else
                {
                    CurrentState = QueenAttackState.PieceReturning;
                    StateTimer = 0f;
                    NPC.netUpdate = true;
                }
            }
        }

        // Attack dispatcher
        private void UpdatePieceAttack(Player target)
        {
            switch (SelectedPiece)
            {
                case ChessPieceType.Bishop: ExecuteBishopAttack(target); break;
                case ChessPieceType.Knight: ExecuteKnightAttack(target); break;
                case ChessPieceType.Queen:  ExecuteQueenAttack(target);  break;
                case ChessPieceType.Rook:   ExecuteRookAttack(target);   break;
            }
        }

        // 1. Bishop: tracking diagonal cross + 0.2s audio cue + ultra-fast strike
        public virtual void ExecuteBishopAttack(Player target)
        {
            const int audioWarningOffset = 12;

            if (AttackTimer == 1)
            {
                bishopTelegraphDuration = isPhase2 ? Main.rand.Next(50, 85) : Main.rand.Next(65, 120);
                bishopAimPos = target.Center;
                bishopSecondWaveFired = false;
            }

            if (AttackTimer < bishopTelegraphDuration - audioWarningOffset)
            {
                bishopAimPos = target.Center;
            }
            else if (AttackTimer == bishopTelegraphDuration - audioWarningOffset && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 1.0f, Pitch = 0.7f }, target.Center);
                SoundEngine.PlaySound(SoundID.MaxMana with { Volume = 0.85f, Pitch = 0.45f }, target.Center);
                QueenParticleSystem.SpawnFlare(bishopAimPos, new Color(255, 130, 210), 2.0f, 16, 0.12f);
                QueenParticleSystem.SpawnRing(bishopAimPos, new Color(255, 130, 210), 60f, 14f, 14, 3.5f);
            }

            if (AttackTimer == bishopTelegraphDuration)
            {
                FireBishopWave(bishopAimPos, isCardinal: false, speed: isPhase2 ? 66f : 58f);
            }

            // Phase 2: quick follow-up cardinal (+) wave
            if (isPhase2 && !bishopSecondWaveFired && AttackTimer == bishopTelegraphDuration + 26)
            {
                bishopSecondWaveFired = true;
                FireBishopWave(target.Center, isCardinal: true, speed: 64f);
            }

            if (AttackTimer >= bishopTelegraphDuration + (isPhase2 ? 60 : 40))
                EndPieceAttack();
        }

        private void FireBishopWave(Vector2 center, bool isCardinal, float speed)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int projType = ModContent.ProjectileType<QueenBishop>();
                int dmg = (int)(NPC.damage * 0.48f);
                const float dist = 1200f;

                Vector2[] dirs = isCardinal
                    ? new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1) }
                    : new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) };

                foreach (Vector2 d in dirs)
                {
                    Vector2 spawnPos = center - d * dist;
                    Vector2 vel = Vector2.Normalize(d) * speed;
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), spawnPos, vel, projType, dmg, 8f, Main.myPlayer);
                }
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item28 with { Volume = 0.9f, Pitch = 0.15f }, center);
                Main.instance.CameraModifiers.Add(new PunchCameraModifier(center, Main.rand.NextVector2CircularEdge(1f, 1f), 7f, 5f, 14, 2000f));
                QueenParticleSystem.SpawnRing(center, new Color(220, 140, 255), 10f, 150f, 18, 4f);
                Vector2 activePos = GetActivePieceWorldPosition();
                for (int i = 0; i < 16; i++)
                {
                    float angle = i * MathHelper.PiOver4;
                    Dust.NewDustPerfect(activePos, DustID.Enchanted_Pink, angle.ToRotationVector2() * 6f, 100, Color.White, 1.35f).noGravity = true;
                    QueenParticleSystem.SpawnSpark(center, angle.ToRotationVector2() * 11f, new Color(230, 160, 255), 1.1f, 18);
                }
            }
        }

        // 2. Knight: bold L-telegraph with player at 90-degree corner + blazing dashes
        public virtual void ExecuteKnightAttack(Player target)
        {
            const float stepSize = 270f;
            int telegraphTicks = isPhase2 ? 38 : 54;
            int maxDashes = isPhase2 ? 3 : 2;
            float dashSpeed = isPhase2 ? 54f : 46f;

            if (AttackTimer == 1)
            {
                knightStep = 0;
                knightStepTimer = 0;
                knightDashCount = 0;
            }

            switch (knightStep)
            {
                case 0:
                    if (knightStepTimer == 0)
                    {
                        knightCornerPos = target.Center;
                        Vector2 chosenOffset = KnightOffsets[Main.rand.Next(KnightOffsets.Length)];
                        bool xIsLongLeg = MathF.Abs(chosenOffset.X) > MathF.Abs(chosenOffset.Y);

                        Vector2 startPos = xIsLongLeg
                            ? knightCornerPos + new Vector2(chosenOffset.X * stepSize, 0f)
                            : knightCornerPos + new Vector2(0f, chosenOffset.Y * stepSize);

                        knightEndPos = xIsLongLeg
                            ? knightCornerPos + new Vector2(0f, -chosenOffset.Y * stepSize)
                            : knightCornerPos + new Vector2(-chosenOffset.X * stepSize, 0f);

                        NPC.Center = startPos;
                        NPC.velocity = Vector2.Zero;
                        NPC.netUpdate = true;

                        if (!Main.dedServ)
                        {
                            SoundEngine.PlaySound(SoundID.Item8 with { Volume = 0.9f, Pitch = 0.15f }, startPos);
                            QueenParticleSystem.SpawnRing(startPos, new Color(210, 225, 255), 10f, 120f, 18, 4f);
                            QueenParticleSystem.SpawnFlare(startPos, Color.White, 1.8f, 20);
                            for (int i = 0; i < 20; i++)
                                Dust.NewDustPerfect(startPos, DustID.SilverCoin, Main.rand.NextVector2Circular(6.5f, 6.5f), 100, Color.White, 1.4f).noGravity = true;
                        }
                    }

                    if (!Main.dedServ)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            float t = Main.rand.NextFloat();
                            Dust.NewDustPerfect(Vector2.Lerp(NPC.Center, knightCornerPos, t) + Main.rand.NextVector2Circular(8f, 8f), DustID.SilverCoin, Vector2.Zero, 100, Color.White, 1.5f).noGravity = true;
                            Dust.NewDustPerfect(Vector2.Lerp(knightCornerPos, knightEndPos, t) + Main.rand.NextVector2Circular(8f, 8f), DustID.Enchanted_Pink, Vector2.Zero, 100, Color.White, 1.5f).noGravity = true;
                        }
                    }

                    knightStepTimer++;
                    if (knightStepTimer >= telegraphTicks)
                    {
                        knightStep = 1;
                        knightStepTimer = 0;
                    }
                    break;

                case 1:
                    if (knightStepTimer == 0 && !Main.dedServ)
                        SoundEngine.PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 0.95f, Pitch = 0.1f }, NPC.Center);

                    if (!Main.dedServ)
                    {
                        Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(16f, 22f), DustID.SilverCoin, -NPC.velocity * 0.15f, 100, Color.White, 1.4f).noGravity = true;
                        QueenParticleSystem.SpawnSpark(NPC.Center + Main.rand.NextVector2Circular(12f, 18f), -NPC.velocity * 0.12f, new Color(210, 230, 255), 1.0f, 14);
                    }

                    if (Vector2.Distance(NPC.Center, knightCornerPos) <= dashSpeed || ++knightStepTimer >= 18)
                    {
                        NPC.Center = knightCornerPos;
                        NPC.velocity = Vector2.Zero;
                        if (!Main.dedServ)
                        {
                            Main.instance.CameraModifiers.Add(new PunchCameraModifier(knightCornerPos, Main.rand.NextVector2CircularEdge(1f, 1f), 6f, 4f, 12, 2000f));
                            QueenParticleSystem.SpawnRing(knightCornerPos, new Color(255, 160, 240), 10f, 130f, 18, 4f);
                            QueenParticleSystem.SpawnFlare(knightCornerPos, Color.White, 1.9f, 18);
                        }
                        knightStep = 2;
                        knightStepTimer = 0;
                    }
                    else
                    {
                        NPC.velocity = NPC.Center.DirectionTo(knightCornerPos) * dashSpeed;
                    }
                    break;

                case 2:
                    if (knightStepTimer == 0 && !Main.dedServ)
                        SoundEngine.PlaySound(SoundID.DD2_MonkStaffSwing with { Volume = 0.95f, Pitch = 0.25f }, NPC.Center);

                    if (!Main.dedServ)
                    {
                        Dust.NewDustPerfect(NPC.Center + Main.rand.NextVector2Circular(16f, 22f), DustID.Enchanted_Pink, -NPC.velocity * 0.15f, 100, Color.White, 1.45f).noGravity = true;
                        QueenParticleSystem.SpawnSpark(NPC.Center + Main.rand.NextVector2Circular(12f, 18f), -NPC.velocity * 0.12f, new Color(255, 140, 230), 1.1f, 14);
                    }

                    if (Vector2.Distance(NPC.Center, knightEndPos) <= dashSpeed || ++knightStepTimer >= 14)
                    {
                        NPC.Center = knightEndPos;
                        NPC.velocity = Vector2.Zero;
                        knightStep = 3;
                        knightStepTimer = 0;
                    }
                    else
                    {
                        NPC.velocity = NPC.Center.DirectionTo(knightEndPos) * dashSpeed;
                    }
                    break;

                case 3:
                    if (knightStepTimer == 0 && !Main.dedServ)
                    {
                        SoundEngine.PlaySound(SoundID.Item71 with { Volume = 0.85f, Pitch = 0.05f }, NPC.Center);
                        Main.instance.CameraModifiers.Add(new PunchCameraModifier(NPC.Center, Main.rand.NextVector2CircularEdge(1f, 1f), 7f, 5f, 14, 2000f));
                        QueenParticleSystem.SpawnRing(NPC.Center, Color.White, 12f, 140f, 18, 4f);
                        for (int i = 0; i < 14; i++)
                            Dust.NewDustPerfect(NPC.Center, DustID.Smoke, Main.rand.NextVector2Circular(5f, 5f), 100, Color.White, 1.3f).noGravity = true;
                    }

                    NPC.velocity *= 0.82f;
                    if (++knightStepTimer >= 10)
                    {
                        knightDashCount++;
                        if (knightDashCount >= maxDashes)
                        {
                            EndPieceAttack();
                        }
                        else
                        {
                            knightStep = 0;
                            knightStepTimer = 0;
                        }
                    }
                    break;
            }
        }

        // 3. Rook: half-screen lane telegraphs + wall of fast QueenRooks
        public virtual void ExecuteRookAttack(Player target)
        {
            int telegraphTicks = isPhase2 ? 40 : 55;

            if (AttackTimer == 1)
            {
                rookSide = Main.rand.Next(8);
                rookAnchorPos = target.Center;
                rookSecondWaveStarted = false;
                rookSecondWaveTimer = 0;
            }

            if (AttackTimer == telegraphTicks)
            {
                FireRookWall(rookSide, rookAnchorPos, isPhase2 ? 36f : 30f);

                if (isPhase2)
                {
                    rookSecondWaveStarted = true;
                    rookSecondWaveTimer = 0;
                    rookSide = (rookSide + 4) % 8; // Perpendicular half-screen cut
                    rookAnchorPos = target.Center;
                }
            }

            if (rookSecondWaveStarted)
            {
                rookSecondWaveTimer++;
                if (rookSecondWaveTimer == telegraphTicks)
                {
                    FireRookWall(rookSide, rookAnchorPos, 36f);
                }
                else if (rookSecondWaveTimer >= telegraphTicks + 65)
                {
                    EndPieceAttack();
                }
            }
            else if (!isPhase2 && AttackTimer >= telegraphTicks + 80)
            {
                EndPieceAttack();
            }
        }

        private void FireRookWall(int side, Vector2 anchor, float speed)
        {
            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int projType = ModContent.ProjectileType<QueenRook>();
                int dmg = (int)(NPC.damage * 0.48f);

                for (int i = 0; i < 8; i++)
                {
                    GetRookLane(side, anchor, i, out Vector2 start, out Vector2 end);
                    Vector2 vel = Vector2.Normalize(end - start) * speed;
                    Projectile.NewProjectile(NPC.GetSource_FromAI(), start, vel, projType, dmg, 10f, Main.myPlayer);
                }
            }

            if (!Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item14 with { Volume = 0.95f, Pitch = -0.25f }, anchor);
                Main.instance.CameraModifiers.Add(new PunchCameraModifier(anchor, Main.rand.NextVector2CircularEdge(1f, 1f), 9f, 5f, 18, 2200f));
                Vector2 activePos = GetActivePieceWorldPosition();
                QueenParticleSystem.SpawnRing(activePos, new Color(110, 220, 255), 14f, 160f, 20, 4.5f);
                for (int i = 0; i < 20; i++)
                {
                    Dust.NewDustPerfect(activePos, DustID.IceTorch, Main.rand.NextVector2Circular(7f, 7f), 100, Color.White, 1.5f).noGravity = true;
                    QueenParticleSystem.SpawnSpark(activePos, Main.rand.NextVector2Circular(12f, 12f), new Color(110, 220, 255), 1.2f, 20);
                }
            }
        }

        private static void GetRookLane(int side, Vector2 anchor, int index, out Vector2 start, out Vector2 end)
        {
            const float dist = 1200f;
            float offset = index * 150f;
            switch (side)
            {
                case 0: start = new Vector2(anchor.X + dist, anchor.Y + offset); end = new Vector2(anchor.X - dist, anchor.Y + offset); break;
                case 1: start = new Vector2(anchor.X - dist, anchor.Y + offset); end = new Vector2(anchor.X + dist, anchor.Y + offset); break;
                case 2: start = new Vector2(anchor.X + dist, anchor.Y - offset); end = new Vector2(anchor.X - dist, anchor.Y - offset); break;
                case 3: start = new Vector2(anchor.X - dist, anchor.Y - offset); end = new Vector2(anchor.X + dist, anchor.Y - offset); break;
                case 4: start = new Vector2(anchor.X + offset, anchor.Y - dist); end = new Vector2(anchor.X + offset, anchor.Y + dist); break;
                case 5: start = new Vector2(anchor.X + offset, anchor.Y + dist); end = new Vector2(anchor.X + offset, anchor.Y - dist); break;
                case 6: start = new Vector2(anchor.X - offset, anchor.Y - dist); end = new Vector2(anchor.X - offset, anchor.Y + dist); break;
                default: start = new Vector2(anchor.X - offset, anchor.Y + dist); end = new Vector2(anchor.X - offset, anchor.Y - dist); break;
            }
        }

        // 4. Queen: 8-ray asterisk with telegraph grace period + Phase 2 rotation
        public virtual void ExecuteQueenAttack(Player target)
        {
            const float laneLength = 1250f;
            const float trailHitboxWidth = 26f;
            int telegraphTicks = isPhase2 ? 35 : 45;
            float cycleSpeed = isPhase2 ? 0.115f : 0.095f;

            if (queenBeamHitCooldown > 0)
                queenBeamHitCooldown--;

            if (AttackTimer == 1)
            {
                queenAttackCenter = target.Center;
                queenAsteriskPieces = new AsteriskPiece[8];

                for (int i = 0; i < 8; i++)
                {
                    float angle = i * MathHelper.PiOver4;
                    Vector2 dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    Vector2[] trail = new Vector2[AsteriskTrailLength];
                    trail[0] = queenAttackCenter;

                    queenAsteriskPieces[i] = new AsteriskPiece
                    {
                        IsBishop = (i % 2) == 1,
                        Direction = dir,
                        Length = laneLength,
                        CurrentPos = queenAttackCenter,
                        EndPos = queenAttackCenter + dir * laneLength,
                        Trail = trail,
                        TrailCount = 1
                    };
                }

                if (!Main.dedServ)
                {
                    SoundEngine.PlaySound(SoundID.Item122 with { Volume = 0.9f, Pitch = 0.1f }, queenAttackCenter);
                    QueenParticleSystem.SpawnRing(queenAttackCenter, new Color(220, 120, 255), 14f, 200f, 24, 5f);
                    QueenParticleSystem.SpawnFlare(queenAttackCenter, Color.White, 2.2f, 28, 0.08f);
                    for (int i = 0; i < 24; i++)
                    {
                        float angle = i * (MathHelper.TwoPi / 24f);
                        Dust.NewDustPerfect(queenAttackCenter, DustID.Enchanted_Pink, angle.ToRotationVector2() * 7f, 100, Color.White, 1.4f).noGravity = true;
                    }
                }
            }

            if (AttackTimer == telegraphTicks - 12 && !Main.dedServ)
            {
                SoundEngine.PlaySound(SoundID.Item29 with { Volume = 0.95f, Pitch = 0.6f }, queenAttackCenter);
                QueenParticleSystem.SpawnRing(queenAttackCenter, Color.White, 90f, 16f, 12, 3.5f);
            }
            if (AttackTimer == telegraphTicks + 1 && !Main.dedServ)
            {
                Main.instance.CameraModifiers.Add(new PunchCameraModifier(queenAttackCenter, Main.rand.NextVector2CircularEdge(1f, 1f), 9f, 5f, 18, 2200f));
                QueenParticleSystem.SpawnRing(queenAttackCenter, new Color(110, 220, 255), 18f, 260f, 22, 5.5f);
            }

            if (AttackTimer > telegraphTicks && queenAsteriskPieces != null)
            {
                int activeTime = AttackTimer - telegraphTicks;
                float pingPong = 0.5f - 0.5f * MathF.Cos(activeTime * cycleSpeed * MathF.PI);
                float rotDelta = isPhase2 ? 0.0065f : 0f;

                for (int i = 0; i < queenAsteriskPieces.Length; i++)
                {
                    AsteriskPiece piece = queenAsteriskPieces[i];
                    if (rotDelta != 0f)
                        piece.Direction = piece.Direction.RotatedBy(rotDelta);

                    piece.EndPos = queenAttackCenter + piece.Direction * piece.Length;
                    piece.CurrentPos = Vector2.Lerp(queenAttackCenter, piece.EndPos, pingPong);

                    int nextCount = Math.Min(piece.TrailCount + 1, AsteriskTrailLength);
                    for (int t = nextCount - 1; t > 0; t--)
                        piece.Trail[t] = piece.Trail[t - 1];

                    piece.Trail[0] = piece.CurrentPos;
                    piece.TrailCount = nextCount;
                    queenAsteriskPieces[i] = piece;

                    if (!Main.dedServ && Main.rand.NextBool(3))
                        Dust.NewDustPerfect(piece.CurrentPos, piece.IsBishop ? DustID.Enchanted_Pink : DustID.IceTorch, Main.rand.NextVector2Circular(1.5f, 1.5f), 100, Color.White, 1.1f).noGravity = true;

                    for (int t = 0; t < piece.TrailCount - 1; t++)
                    {
                        float progress = 1f - (float)t / (piece.TrailCount - 1);
                        CheckQueenBeamCollision(target, piece.Trail[t], piece.Trail[t + 1],
                            MathHelper.Lerp(trailHitboxWidth * 0.45f, trailHitboxWidth, progress),
                            MathHelper.Lerp(0.35f, 1f, progress));
                        if (queenBeamHitCooldown > 0)
                            break;
                    }
                }
            }

            int maxQueenTicks = isPhase2 ? 320 : 420;
            if (AttackTimer >= maxQueenTicks)
                EndPieceAttack();
        }

        private void CheckQueenBeamCollision(Player target, Vector2 beamStart, Vector2 beamEnd, float beamWidth, float damageScale = 1f)
        {
            if (queenBeamHitCooldown > 0 || target.dead || !target.active || Vector2.DistanceSquared(beamStart, beamEnd) < 1f)
                return;

            float collisionPoint = 0f;
            if (!Collision.CheckAABBvLineCollision(target.Hitbox.TopLeft(), target.Hitbox.Size(), beamStart, beamEnd, beamWidth, ref collisionPoint))
                return;

            if (Main.netMode != NetmodeID.MultiplayerClient)
            {
                int finalDamage = Math.Max(1, (int)((NPC.damage * 0.48f) * damageScale));
                target.Hurt(PlayerDeathReason.ByNPC(NPC.whoAmI), finalDamage, target.Center.X >= beamStart.X ? 1 : -1);
            }

            queenBeamHitCooldown = 14;
        }

        // Halo piece world positions
        private Vector2 GetHaloPiecePosition(int slotIndex)
        {
            float angle = (haloOrbitTimer + spinAngleOffset) + slotIndex * (MathHelper.TwoPi / HaloPieceCount);
            return GetHaloPiecePositionRaw(angle);
        }

        private Vector2 GetHaloPiecePositionRaw(float angle)
        {
            float breath = MathF.Sin(animTimer * 1.5f);
            float rx = RadiusX + breath * 8f;
            float ry = RadiusY + breath * 3f;
            float cos = MathF.Cos(TiltAngle);
            float sin = MathF.Sin(TiltAngle);
            float rawX = MathF.Cos(angle) * rx;
            float rawY = MathF.Sin(angle) * ry;

            return NPC.Center + new Vector2(0f, 10f) + new Vector2(rawX * cos - rawY * sin, rawX * sin + rawY * cos);
        }

        public Vector2 GetActivePieceWorldPosition()
        {
            Vector2 haloSlot = GetHaloPiecePosition(SelectedHaloIndex);
            Vector2 overhead = NPC.Center + new Vector2(0f, -150f);

            return CurrentState switch
            {
                QueenAttackState.PieceAscending => Vector2.Lerp(haloSlot, overhead, MathHelper.SmoothStep(0f, 1f, Math.Clamp(StateTimer / CurrentAscendDuration, 0f, 1f))),
                QueenAttackState.PieceAttacking => overhead + new Vector2(0f, MathF.Sin(animTimer * 2f) * 6f),
                QueenAttackState.PieceReturning => Vector2.Lerp(overhead, haloSlot, MathHelper.SmoothStep(0f, 1f, Math.Clamp(StateTimer / ReturnDurationTicks, 0f, 1f))),
                _ => haloSlot
            };
        }

        private static Texture2D GetPieceTexture(ChessPieceType type) => type switch
        {
            ChessPieceType.Bishop => texBishop?.Value,
            ChessPieceType.Knight => texKnight?.Value,
            ChessPieceType.Queen  => texQueen?.Value,
            ChessPieceType.Rook   => texRook?.Value,
            _ => null
        };

        // PreDraw rendering
        public override bool PreDraw(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            Texture2D tex = TextureAssets.Npc[Type].Value;
            if (tex == null) return false;

            bool isFacingRight = NPC.spriteDirection == 1;
            SpriteEffects effects = isFacingRight ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
            Vector2 origin = new Vector2(tex.Width * 0.5f, tex.Height * 0.5f);

            float floatX = MathF.Sin(animTimer * 1.4f) * 6f;
            float floatY = MathF.Cos(animTimer * 2.8f) * 9f;
            Vector2 drawCenter = NPC.Center - screenPos + new Vector2(floatX, floatY);

            float breathe = MathF.Sin(animTimer * 2.2f);
            float baseScale = NPC.scale * (208f / tex.Height);
            Vector2 scaleVec = new Vector2(1f - breathe * 0.035f, 1f + breathe * 0.035f) * baseScale;

            float tilt = MathHelper.Clamp(NPC.velocity.X * 0.02f, -0.15f, 0.15f);
            float sway = MathF.Sin(animTimer * 1.8f) * 0.03f;
            float rot = NPC.rotation + tilt + (isFacingRight ? sway : -sway);

            DrawChessHalo(spriteBatch, screenPos, drawColor, isFront: false);

            if (CurrentState == QueenAttackState.PieceAttacking)
                DrawAttackTelegraphs(spriteBatch, screenPos);

            // Ethereal body bloom
            Texture2D bodyGlow = glowTexture?.Value;
            if (bodyGlow != null)
            {
                Vector2 bgOrigin = new Vector2(bodyGlow.Width * 0.5f, bodyGlow.Height * 0.5f);
                Color auraCol = (isPhase2 ? new Color(255, 110, 220, 0) : new Color(200, 215, 255, 0)) * (0.28f + 0.1f * MathF.Sin(animTimer * 3f));
                spriteBatch.Draw(bodyGlow, drawCenter, null, auraCol, animTimer * 0.2f, bgOrigin, new Vector2(2.4f, 3.6f), SpriteEffects.None, 0f);
            }

            // Motion afterimages
            if (NPC.velocity.LengthSquared() > 0.8f)
            {
                for (int i = NPC.oldPos.Length - 1; i > 0; i--)
                {
                    if (NPC.oldPos[i] == Vector2.Zero) continue;
                    float factor = (float)(NPC.oldPos.Length - i) / NPC.oldPos.Length;
                    Vector2 oldPos = NPC.oldPos[i] + new Vector2(NPC.width * 0.5f, NPC.height * 0.5f) - screenPos + new Vector2(floatX, floatY);
                    Color shadowColor = (isPhase2 ? new Color(255, 140, 220) : drawColor * 0.45f) * (factor * 0.35f);
                    shadowColor.A = (byte)(180 * factor * 0.35f);
                    spriteBatch.Draw(tex, oldPos, null, shadowColor, rot, origin, scaleVec, effects, 0f);
                }
            }

            spriteBatch.Draw(tex, drawCenter, null, drawColor, rot, origin, scaleVec, effects, 0f);
            DrawChessHalo(spriteBatch, screenPos, drawColor, isFront: true);
            DrawElevatedActivePiece(spriteBatch, screenPos);

            if (CurrentState == QueenAttackState.PieceAttacking && SelectedPiece == ChessPieceType.Queen)
                DrawQueenAsteriskAttack(spriteBatch, screenPos, drawColor);

            return false;
        }

        // Attack telegraph beams
        private void DrawAttackTelegraphs(SpriteBatch spriteBatch, Vector2 screenPos)
        {
            Texture2D beamTex = glowTexture?.Value;
            if (beamTex == null) return;

            int rookTelegraphTicks = isPhase2 ? 40 : 55;
            int queenTelegraphTicks = isPhase2 ? 35 : 45;

            bool hasTelegraph =
                (SelectedPiece == ChessPieceType.Knight && knightStep == 0) ||
                (SelectedPiece == ChessPieceType.Bishop && AttackTimer <= bishopTelegraphDuration) ||
                (SelectedPiece == ChessPieceType.Rook && (AttackTimer <= rookTelegraphTicks || (rookSecondWaveStarted && rookSecondWaveTimer <= rookTelegraphTicks))) ||
                (SelectedPiece == ChessPieceType.Queen && AttackTimer <= queenTelegraphTicks && queenAsteriskPieces != null);

            if (!hasTelegraph) return;

            spriteBatch.End();
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);

            float pulse = 0.7f + 0.3f * MathF.Sin(animTimer * 8f);

            switch (SelectedPiece)
            {
                case ChessPieceType.Knight:
                    {
                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, NPC.Center, knightCornerPos, new Color(220, 235, 255) * (0.75f * pulse), 1.9f);
                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, knightCornerPos, knightEndPos, new Color(255, 160, 240) * (0.75f * pulse), 1.9f);
                        Vector2 cornerOrigin = new Vector2(beamTex.Width * 0.5f, beamTex.Height * 0.5f);
                        spriteBatch.Draw(beamTex, knightCornerPos - screenPos, null, Color.White * 0.75f, animTimer, cornerOrigin, 1.6f * pulse, SpriteEffects.None, 0f);
                    }
                    break;

                case ChessPieceType.Bishop:
                    {
                        const float dist = 1200f;
                        bool locked = AttackTimer >= bishopTelegraphDuration - 12;
                        Color bishopColor = (locked ? new Color(255, 120, 180) : new Color(210, 225, 255)) * (0.65f * pulse);
                        float width = locked ? 1.5f : 1.0f;

                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, bishopAimPos + new Vector2( dist,  dist), bishopAimPos, bishopColor, width);
                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, bishopAimPos + new Vector2(-dist,  dist), bishopAimPos, bishopColor, width);
                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, bishopAimPos + new Vector2( dist, -dist), bishopAimPos, bishopColor, width);
                        DrawTelegraphBeam(spriteBatch, beamTex, screenPos, bishopAimPos + new Vector2(-dist, -dist), bishopAimPos, bishopColor, width);

                        Texture2D pixel = TextureAssets.MagicPixel.Value;
                        if (pixel != null && bishopTelegraphDuration > 12)
                        {
                            float lockProgress = Math.Clamp((float)AttackTimer / (bishopTelegraphDuration - 12), 0f, 1f);
                            float ringRadius = MathHelper.Lerp(130f, 28f, lockProgress);
                            QueenParticleSystem.DrawRing(spriteBatch, pixel, bishopAimPos - screenPos, ringRadius, locked ? 4f : 2.5f, bishopColor, 32);
                        }
                    }
                    break;

                case ChessPieceType.Rook:
                    {
                        Color rookColor = new Color(140, 220, 255) * (0.65f * pulse);
                        Texture2D pixel = TextureAssets.MagicPixel.Value;
                        if (pixel != null)
                        {
                            // Highlight entire targeted half-screen danger zone
                            Vector2 zoneOrigin = rookAnchorPos - screenPos;
                            int x = (rookSide >= 4 && rookSide <= 5) ? (int)zoneOrigin.X : (rookSide >= 6 ? (int)(zoneOrigin.X - 1200f) : (int)(zoneOrigin.X - 1200f));
                            int y = (rookSide <= 1) ? (int)zoneOrigin.Y : (rookSide <= 3 ? (int)(zoneOrigin.Y - 1200f) : (int)(zoneOrigin.Y - 1200f));
                            int w = (rookSide >= 4) ? 1200 : 2400;
                            int h = (rookSide <= 3) ? 1200 : 2400;
                            spriteBatch.Draw(pixel, new Rectangle(x, y, w, h), new Color(90, 190, 255) * (0.11f * pulse));
                        }

                        for (int i = 0; i < 8; i++)
                        {
                            GetRookLane(rookSide, rookAnchorPos, i, out Vector2 start, out Vector2 end);
                            DrawTelegraphBeam(spriteBatch, beamTex, screenPos, start, end, rookColor, 1.45f);
                        }
                    }
                    break;

                case ChessPieceType.Queen:
                    {
                        for (int i = 0; i < queenAsteriskPieces.Length; i++)
                        {
                            AsteriskPiece p = queenAsteriskPieces[i];
                            Color c = (p.IsBishop ? new Color(220, 120, 255) : new Color(110, 220, 255)) * (0.55f * pulse);
                            DrawTelegraphBeam(spriteBatch, beamTex, screenPos, queenAttackCenter, p.EndPos, c, 0.95f);
                        }

                        Texture2D pixel = TextureAssets.MagicPixel.Value;
                        if (pixel != null)
                        {
                            QueenParticleSystem.DrawRing(spriteBatch, pixel, queenAttackCenter - screenPos, 56f + 10f * MathF.Sin(animTimer * 6f), 3f, Color.White * 0.65f, 32);
                        }
                    }
                    break;
            }

            spriteBatch.End();
            spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);
        }

        private static void DrawTelegraphBeam(SpriteBatch spriteBatch, Texture2D tex, Vector2 screenPos, Vector2 worldStart, Vector2 worldEnd, Color color, float thickness)
        {
            Vector2 p1 = worldStart - screenPos;
            Vector2 p2 = worldEnd - screenPos;
            Vector2 diff = p2 - p1;
            float len = diff.Length();
            if (len <= 1f) return;

            Vector2 origin = new Vector2(0f, tex.Height * 0.5f);
            spriteBatch.Draw(tex, p1, null, color, diff.ToRotation(), origin, new Vector2(len / tex.Width, thickness), SpriteEffects.None, 0f);
        }

        // Queen asterisk beams & pieces
        private void DrawQueenAsteriskAttack(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor)
        {
            if (queenAsteriskPieces == null) return;

            Texture2D trailTex = glowTexture?.Value;
            if (trailTex != null)
            {
                spriteBatch.End();
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.Additive, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);

                Vector2 origin = new Vector2(0f, trailTex.Height * 0.5f);

                for (int i = 0; i < queenAsteriskPieces.Length; i++)
                {
                    AsteriskPiece piece = queenAsteriskPieces[i];
                    if (piece.Trail == null || piece.TrailCount <= 1) continue;

                    Color baseTint = piece.IsBishop ? new Color(220, 120, 255) : new Color(110, 220, 255);

                    for (int t = 0; t < piece.TrailCount - 1; t++)
                    {
                        float progress = 1f - (float)t / (piece.TrailCount - 1);
                        Vector2 p1 = piece.Trail[t] - screenPos;
                        Vector2 p2 = piece.Trail[t + 1] - screenPos;
                        Vector2 seg = p2 - p1;
                        float segLen = seg.Length();
                        if (segLen <= 0.5f) continue;

                        Vector2 drawStart = p1 - (seg / segLen) * 8f;
                        float scaleX = (segLen + 16f) / trailTex.Width;
                        float scaleY = MathHelper.Lerp(0.28f, 0.85f, progress);
                        spriteBatch.Draw(trailTex, drawStart, null, baseTint * (progress * 0.85f), seg.ToRotation(), origin, new Vector2(scaleX, scaleY), SpriteEffects.None, 0f);
                    }
                }

                spriteBatch.End();
                spriteBatch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullCounterClockwise, null, Main.GameViewMatrix.TransformationMatrix);
            }

            for (int i = 0; i < queenAsteriskPieces.Length; i++)
            {
                AsteriskPiece piece = queenAsteriskPieces[i];
                Texture2D pieceTex = GetPieceTexture(piece.IsBishop ? ChessPieceType.Bishop : ChessPieceType.Rook);
                if (pieceTex == null) continue;

                Vector2 drawPos = piece.CurrentPos - screenPos;
                Vector2 pieceOrigin = new Vector2(pieceTex.Width * 0.5f, pieceTex.Height * 0.5f);
                spriteBatch.Draw(pieceTex, drawPos, null, drawColor, MathF.Sin(animTimer * 2f + i) * 0.08f, pieceOrigin, HaloPieceHeight / pieceTex.Height, SpriteEffects.None, 0f);
            }
        }

        // Halo drawing
        private void DrawChessHalo(SpriteBatch spriteBatch, Vector2 screenPos, Color drawColor, bool isFront)
        {
            Texture2D glowTex = glowTexture?.Value;
            Vector2 glowOrigin = glowTex != null ? new Vector2(glowTex.Width * 0.5f, glowTex.Height * 0.5f) : Vector2.Zero;

            for (int i = 0; i < HaloPieceCount; i++)
            {
                bool isElevated = (i == SelectedHaloIndex) &&
                    (CurrentState == QueenAttackState.PieceAscending ||
                     CurrentState == QueenAttackState.PieceAttacking ||
                     CurrentState == QueenAttackState.PieceReturning);

                if (isElevated) continue;

                float slotAngle = (haloOrbitTimer + spinAngleOffset) + i * (MathHelper.TwoPi / HaloPieceCount);
                float depthSin = MathF.Sin(slotAngle);
                if ((depthSin >= 0f) != isFront) continue;

                Texture2D pieceTex = GetPieceTexture(HaloPieceSlots[i]);
                if (pieceTex == null) continue;

                Vector2 drawPos = GetHaloPiecePosition(i) - screenPos;
                float depthScale = MathHelper.Lerp(0.82f, 1.15f, (depthSin + 1f) * 0.5f);
                float scale = (HaloPieceHeight / pieceTex.Height) * depthScale;
                Vector2 origin = new Vector2(pieceTex.Width * 0.5f, pieceTex.Height * 0.5f);

                if (glowTex != null)
                {
                    Color baseGlow = isPhase2 ? new Color(255, 130, 220, 0) : new Color(220, 230, 255, 0);
                    spriteBatch.Draw(glowTex, drawPos, null, baseGlow * (0.35f + 0.15f * depthSin), 0f, glowOrigin, 0.45f * depthScale, SpriteEffects.None, 0f);
                }

                Color pieceColor = drawColor * MathHelper.Lerp(0.70f, 1f, (depthSin + 1f) * 0.5f);
                spriteBatch.Draw(pieceTex, drawPos, null, pieceColor, MathF.Sin(animTimer + i) * 0.08f, origin, scale, SpriteEffects.None, 0f);
            }
        }

        // Elevated piece drawing
        private void DrawElevatedActivePiece(SpriteBatch spriteBatch, Vector2 screenPos)
        {
            if (CurrentState != QueenAttackState.PieceAscending &&
                CurrentState != QueenAttackState.PieceAttacking &&
                CurrentState != QueenAttackState.PieceReturning)
                return;

            Texture2D pieceTex = GetPieceTexture(SelectedPiece);
            if (pieceTex == null) return;

            Vector2 drawPos = GetActivePieceWorldPosition() - screenPos;
            Vector2 origin = new Vector2(pieceTex.Width * 0.5f, pieceTex.Height * 0.5f);

            float normalScale = HaloPieceHeight / pieceTex.Height;
            float maxScale = ElevatedPieceHeight / pieceTex.Height;

            float currentScale = CurrentState switch
            {
                QueenAttackState.PieceAscending => MathHelper.Lerp(normalScale, maxScale, MathHelper.SmoothStep(0f, 1f, Math.Clamp(StateTimer / CurrentAscendDuration, 0f, 1f))),
                QueenAttackState.PieceAttacking => maxScale * (1f + MathF.Sin(animTimer * 3f) * 0.05f),
                QueenAttackState.PieceReturning => MathHelper.Lerp(maxScale, normalScale, MathHelper.SmoothStep(0f, 1f, Math.Clamp(StateTimer / ReturnDurationTicks, 0f, 1f))),
                _ => normalScale
            };

            Texture2D glowTex = glowTexture?.Value;
            if (glowTex != null)
            {
                Vector2 glowOrigin = new Vector2(glowTex.Width * 0.5f, glowTex.Height * 0.5f);
                Color auraBase = isPhase2 ? new Color(255, 130, 220, 0) : new Color(255, 255, 255, 0);
                Color auraColor = auraBase * (0.65f + (0.5f + 0.5f * MathF.Sin(animTimer * 4f)) * 0.25f);
                spriteBatch.Draw(glowTex, drawPos, null, auraColor, animTimer * 0.5f, glowOrigin, currentScale * 2.2f, SpriteEffects.None, 0f);
            }

            spriteBatch.Draw(pieceTex, drawPos, null, Color.White, MathF.Sin(animTimer * 1.5f) * 0.06f, origin, currentScale, SpriteEffects.None, 0f);
        }
    }
}
