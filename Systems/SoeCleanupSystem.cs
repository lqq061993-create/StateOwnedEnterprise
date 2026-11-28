using Game;
using Game.Buildings;
using Game.Common;
using Game.Simulation;
using Game.Tools;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 在存档和原版实体清理之前回收已拆除建筑的余额，并维护租户标记。
    /// </summary>
    [Preserve]
    public partial class SoeCleanupSystem : GameSystemBase
    {
        private CitySystem m_CitySystem;
        private EntityQuery m_OwnedQuery;
        private EntityQuery m_TagQuery;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_CitySystem = World.GetOrCreateSystemManaged<CitySystem>();
            m_OwnedQuery = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadWrite<SoeBuildingOwned>() },
                Options = EntityQueryOptions.IncludeDisabledEntities,
            });
            m_TagQuery = GetEntityQuery(ComponentType.ReadWrite<SoeCompanyTag>());
        }

        [Preserve]
        protected override void OnUpdate()
        {
            Entity city = m_CitySystem.City;
            EntityManager em = EntityManager;
            if (city == Entity.Null || !em.Exists(city) || !em.HasComponent<SoeTreasury>(city)) return;

            RecoverDeferredBalances(em, city);

            using (NativeArray<Entity> ownedEntities = m_OwnedQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < ownedEntities.Length; i++)
                {
                    Entity building = ownedEntities[i];
                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);

                    // 关键防护：移动/升级/拆除预览等 Temp 复制实体绝不能回收余额或改写真实公司的 Tag（防刷钱与关联串位）
                    if (em.HasComponent<Temp>(building))
                    {
                        em.RemoveComponent<SoeBuildingOwned>(building);
                        if (em.HasComponent<SoeEnterpriseEmployment>(building))
                            em.RemoveComponent<SoeEnterpriseEmployment>(building);
                        if (em.HasBuffer<SoeProtectedEmployee>(building))
                            em.RemoveComponent<SoeProtectedEmployee>(building);
                        continue;
                    }

                    if (em.HasComponent<Deleted>(building) || !em.HasComponent<Building>(building))
                    {
                        if (owned.m_Balance > 0L && !TryRecoverBalance(em, city, building, owned.m_Balance))
                        {
                            DynamicBuffer<SoeRecoveryEntry> deferred = em.HasBuffer<SoeRecoveryEntry>(city)
                                ? em.GetBuffer<SoeRecoveryEntry>(city)
                                : em.AddBuffer<SoeRecoveryEntry>(city);
                            deferred.Add(new SoeRecoveryEntry { m_Amount = owned.m_Balance });
                            Mod.Log?.Warn($"[SOE] recovery deferred for building {building.Index}: treasury is full");
                        }
                        em.RemoveComponent<SoeBuildingOwned>(building);
                        if (em.HasComponent<SoeEnterpriseEmployment>(building))
                            em.RemoveComponent<SoeEnterpriseEmployment>(building);
                        if (em.HasBuffer<SoeProtectedEmployee>(building))
                            em.RemoveComponent<SoeProtectedEmployee>(building);
                        SoeCompanyLookup.ClearCompanyTag(em, owned.m_Company, building);
                        continue;
                    }

                    Entity company = owned.m_Company;
                    if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity property)
                        || property != building)
                    {
                        SoeCompanyLookup.ClearCompanyTag(em, company, building);
                        company = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
                        if (company != owned.m_Company)
                        {
                            owned.m_Company = company;
                            em.SetComponentData(building, owned);
                        }
                    }

                    if (company != Entity.Null)
                    {
                        SoeCompanyLookup.EnsureCompanyTag(em, company, building);
                    }
                }
            }

            using (NativeArray<Entity> tagEntities = m_TagQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < tagEntities.Length; i++)
                {
                    Entity company = tagEntities[i];
                    if (em.HasComponent<Temp>(company))
                    {
                        em.RemoveComponent<SoeCompanyTag>(company);
                        continue;
                    }
                    SoeCompanyTag tag = em.GetComponentData<SoeCompanyTag>(company);
                    if (tag.m_Building == Entity.Null || !em.Exists(tag.m_Building)
                        || em.HasComponent<Temp>(tag.m_Building)
                        || !em.HasComponent<SoeBuildingOwned>(tag.m_Building)
                        || em.GetComponentData<SoeBuildingOwned>(tag.m_Building).m_Company != company)
                    {
                        em.RemoveComponent<SoeCompanyTag>(company);
                    }
                }
            }
        }

        private static void RecoverDeferredBalances(EntityManager em, Entity city)
        {
            if (!em.HasBuffer<SoeRecoveryEntry>(city)) return;
            DynamicBuffer<SoeRecoveryEntry> deferred = em.GetBuffer<SoeRecoveryEntry>(city);
            for (int i = deferred.Length - 1; i >= 0; i--)
            {
                if (TryRecoverBalance(em, city, Entity.Null, deferred[i].m_Amount))
                {
                    deferred.RemoveAt(i);
                }
            }
        }

        private static bool TryRecoverBalance(EntityManager em, Entity city, Entity building, long amount)
        {
            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
            if (!TransferMath.TryAdd(treasury.m_Balance, amount, out long balance)) return false;

            treasury.m_Balance = balance;
            treasury.m_LifetimeRemitted = TransferMath.TryAdd(treasury.m_LifetimeRemitted, amount, out long remitted)
                ? remitted : long.MaxValue;
            em.SetComponentData(city, treasury);
            SoeLedger.Append(em, city, SoeLedgerEntry.KindCleanup, SoeLedgerEntry.ScopeTreasury, building, amount, balance);
            return true;
        }
    }
}
