using Game;
using Game.City;
using Game.SceneFlow;
using Game.Serialization;
using Game.Simulation;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 确保城市实体上存在 SoeTreasury 与流水 buffer。
    /// 城市实体由 CitySystem 持有，读档后也会走这里补齐。
    /// </summary>
    [Preserve]
    public partial class SoeTreasuryInitSystem : GameSystemBase
    {
        private CitySystem m_CitySystem;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
        }

        [Preserve]
        protected override void OnUpdate()
        {
            if (GameManager.instance == null || GameManager.instance.gameMode != GameMode.Game) return;
            Entity city = m_CitySystem.City;
            EnsureInitialized(EntityManager, city);
        }

        public static void EnsureInitialized(EntityManager em, Entity city)
        {
            if (city == Entity.Null || !em.Exists(city) || !em.HasComponent<PlayerMoney>(city)) return;

            if (!em.HasComponent<SoeTreasury>(city))
            {
                SoeTreasury treasury = SoeTreasury.CreateDefault();
                if (Mod.Settings != null)
                {
                    treasury.AutoRemit = Mod.Settings.AutoRemit;
                    treasury.AutoSubsidy = Mod.Settings.AutoSubsidy;
                }
                em.AddComponentData(city, treasury);
            }

            if (!em.HasBuffer<SoeLedgerEntry>(city))
            {
                em.AddBuffer<SoeLedgerEntry>(city);
            }

            if (!em.HasComponent<SoeCityPolicies>(city))
            {
                em.AddComponentData(city, SoeCityPolicies.CreateDefault());
            }
        }
    }
}
