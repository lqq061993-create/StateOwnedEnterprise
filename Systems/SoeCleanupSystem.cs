using Game;
using Game.Buildings;
using Game.City;
using Game.Common;
using Game.Companies;
using Game.Simulation;
using StateOwnedEnterprise.Logic;
using Unity.Collections;
using Unity.Entities;
using UnityEngine.Scripting;

namespace StateOwnedEnterprise.Systems
{
    /// <summary>
    /// 国企数据的清理与自愈。
    ///
    /// 为什么必须存在（反编译核实）：原版 RemovedSystem 的 m_DeletedCompanies 查询是
    /// CompanyNotifications + Deleted + Exclude&lt;Temp&gt;，它只处理带 CompanyNotifications 的
    /// 已删除公司，**没有任何路径会调用我们的清理逻辑**。公司实体被直接销毁时，
    /// 若不在这里兜住，账上的钱会静默消失。
    ///
    /// 三类职责：
    /// 1. 建筑已删除但还挂着 SoeBuildingOwned → 余额并回国库并记流水。
    /// 2. 建筑还在但 m_Company 已失效 → 按 PropertyRenter 反查重新绑定，失败则置 Null 等待入驻。
    /// 3. 公司实体上的 SoeCompanyTag 指向的建筑已不存在 → 移除该标记。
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
            m_OwnedQuery = GetEntityQuery(ComponentType.ReadWrite<SoeBuildingOwned>());
            m_TagQuery = GetEntityQuery(ComponentType.ReadWrite<SoeCompanyTag>());
        }

        [Preserve]
        protected override void OnUpdate()
        {
            Entity city = m_CitySystem.City;
            if (city == Entity.Null || !EntityManager.HasComponent<SoeTreasury>(city)) return;

            EntityManager em = EntityManager;

            // --- 1 & 2: 处理建筑侧的权威记录 ---
            using (NativeArray<Entity> ownedEntities = m_OwnedQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < ownedEntities.Length; i++)
                {
                    Entity building = ownedEntities[i];
                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(building);

                    // 建筑本身已删除：余额并回国库
                    if (em.HasComponent<Deleted>(building) || !em.HasComponent<Building>(building))
                    {
                        if (owned.m_Balance > 0L)
                        {
                            SoeTreasury treasury = em.GetComponentData<SoeTreasury>(city);
                            if (TransferMath.TryAdd(treasury.m_Balance, owned.m_Balance, out long newBalance))
                            {
                                treasury.m_Balance = newBalance;
                                treasury.m_LifetimeRemitted = SafeAdd(treasury.m_LifetimeRemitted, owned.m_Balance);
                                em.SetComponentData(city, treasury);
                                SoeLedger.Append(em, city, SoeLedgerEntry.KindCleanup,
                                    SoeLedgerEntry.ScopeTreasury, building, owned.m_Balance, newBalance);
                            }
                            else
                            {
                                Mod.Log?.Warn($"[SOE] cleanup skipped treasury merge for building {building.Index}: treasury overflow (balance={owned.m_Balance})");
                            }
                        }
                        em.RemoveComponent<SoeBuildingOwned>(building);
                        continue;
                    }

                    // 建筑存在，检查公司绑定是否还有效（未删除且仍在租用该建筑）
                    Entity company = owned.m_Company;
                    bool companyValid = company != Entity.Null
                                        && em.Exists(company)
                                        && !em.HasComponent<Deleted>(company)
                                        && em.HasComponent<CompanyData>(company)
                                        && em.HasComponent<PropertyRenter>(company)
                                        && em.GetComponentData<PropertyRenter>(company).m_Property == building;

                    if (!companyValid)
                    {
                        if (company != Entity.Null && em.Exists(company) && em.HasComponent<SoeCompanyTag>(company))
                        {
                            SoeCompanyTag oldTag = em.GetComponentData<SoeCompanyTag>(company);
                            if (oldTag.m_Building == building)
                            {
                                em.RemoveComponent<SoeCompanyTag>(company);
                            }
                        }

                        Entity found = SoeCompanyLookup.FindCompanyOfBuilding(em, building);
                        if (found != Entity.Null)
                        {
                            owned.m_Company = found;
                            em.SetComponentData(building, owned);
                            // 反向补一个 tag，保证双向一致
                            if (!em.HasComponent<SoeCompanyTag>(found))
                                em.AddComponentData(found, SoeCompanyTag.CreateDefault(building));
                            else
                            {
                                SoeCompanyTag tag = em.GetComponentData<SoeCompanyTag>(found);
                                tag.m_Building = building;
                                em.SetComponentData(found, tag);
                            }
                        }
                        else if (owned.m_Company != Entity.Null)
                        {
                            // 公司真的没了且暂时无新公司：清空指向，等待入驻，余额保留
                            owned.m_Company = Entity.Null;
                            em.SetComponentData(building, owned);
                        }
                    }
                }
            }

            // --- 3: 处理公司侧的缓存标记 ---
            using (NativeArray<Entity> tagEntities = m_TagQuery.ToEntityArray(Allocator.Temp))
            {
                for (int i = 0; i < tagEntities.Length; i++)
                {
                    Entity company = tagEntities[i];
                    SoeCompanyTag tag = em.GetComponentData<SoeCompanyTag>(company);

                    bool buildingValid = tag.m_Building != Entity.Null
                                         && em.Exists(tag.m_Building)
                                         && em.HasComponent<SoeBuildingOwned>(tag.m_Building)
                                         && em.GetComponentData<SoeBuildingOwned>(tag.m_Building).m_Company == company;

                    if (!buildingValid)
                    {
                        em.RemoveComponent<SoeCompanyTag>(company);
                    }
                }
            }
        }

        private static long SafeAdd(long a, long b)
        {
            return TransferMath.TryAdd(a, b, out long r) ? r : long.MaxValue;
        }
    }
}
