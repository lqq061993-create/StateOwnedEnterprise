using Game.Buildings;
using Game.Common;
using Game.Companies;
using Game.Economy;
using Unity.Entities;

namespace StateOwnedEnterprise
{
    /// <summary>
    /// 公司 ↔ 建筑 的查找工具。
    ///
    /// 引用方向（反编译 Game.dll 核实）：
    ///   Game.Buildings.PropertyRenter { Entity m_Property; Int32 m_Rent; } —— 挂在**公司/住户实体**上，
    ///   m_Property 指向建筑。建筑侧靠 DynamicBuffer&lt;Game.Buildings.Renter&gt; 反查（RenterJob 里 m_Renters + AddRenter）。
    /// 建筑查找只检查租户列表，并验证租约是否仍指向该建筑。
    /// </summary>
    public static class SoeCompanyLookup
    {
        /// <summary>
        /// 给一个建筑实体，找出当前占据它的公司实体。找不到返回 Entity.Null。
        /// 优先走建筑的 Renter buffer（正向、O(住户数)），再校验 m_Property 回指一致与未删除。
        /// </summary>
        public static Entity FindCompanyOfBuilding(EntityManager em, Entity building)
        {
            if (building == Entity.Null || !em.Exists(building) || em.HasComponent<Deleted>(building)) return Entity.Null;
            if (!em.HasBuffer<Renter>(building)) return Entity.Null;

            DynamicBuffer<Renter> renters = em.GetBuffer<Renter>(building, true);
            for (int i = 0; i < renters.Length; i++)
            {
                Entity renter = renters[i].m_Renter;
                if (renter == Entity.Null || !em.Exists(renter) || em.HasComponent<Deleted>(renter)) continue;
                if (!em.HasComponent<CompanyData>(renter)) continue;
                if (!em.HasComponent<CompanyStatisticData>(renter)) continue;
                if (!em.HasComponent<PropertyRenter>(renter)) continue;

                PropertyRenter pr = em.GetComponentData<PropertyRenter>(renter);
                if (pr.m_Property == building) return renter;
            }
            return Entity.Null;
        }

        /// <summary>
        /// 给一个公司实体，找出它占据的建筑。找不到返回 Entity.Null。
        /// </summary>
        public static Entity FindBuildingOfCompany(EntityManager em, Entity company)
        {
            if (company == Entity.Null || !em.Exists(company) || em.HasComponent<Deleted>(company)) return Entity.Null;
            if (!em.HasComponent<PropertyRenter>(company)) return Entity.Null;

            PropertyRenter pr = em.GetComponentData<PropertyRenter>(company);
            Entity building = pr.m_Property;
            if (building == Entity.Null || !em.Exists(building) || em.HasComponent<Deleted>(building)) return Entity.Null;
            if (!em.HasBuffer<Renter>(building)) return Entity.Null;

            // Eviction can remove the renter before the company-side lease is cleared.
            DynamicBuffer<Renter> renters = em.GetBuffer<Renter>(building, true);
            for (int i = 0; i < renters.Length; i++)
            {
                if (renters[i].m_Renter == company) return building;
            }
            return Entity.Null;
        }

        /// <summary>
        /// 判定一个公司实体是否属于「经营性企业」：
        /// 校验未删除、具有 CompanyData / PropertyRenter / CompanyStatisticData，且所租建筑存在、未删除并带有 Building 组件。
        /// </summary>
        public static bool IsOperatingCompany(EntityManager em, Entity company, out Entity building)
        {
            building = Entity.Null;

            if (company == Entity.Null || !em.Exists(company) || em.HasComponent<Deleted>(company)) return false;
            if (!em.HasComponent<CompanyData>(company)) return false;
            if (!em.HasComponent<PropertyRenter>(company)) return false;
            // 统计组件是我们结算的数据源，没有它就无法驱动账户
            if (!em.HasComponent<CompanyStatisticData>(company)) return false;

            Entity b = FindBuildingOfCompany(em, company);
            if (b == Entity.Null || !em.Exists(b) || !em.HasComponent<Building>(b) || em.HasComponent<Deleted>(b))
                return false;

            building = b;
            return true;
        }

        internal static void EnsureCompanyTag(EntityManager em, Entity company, Entity building)
        {
            if (!em.HasComponent<SoeCompanyTag>(company))
            {
                em.AddComponentData(company, SoeCompanyTag.CreateDefault(building));
            }
            else if (em.GetComponentData<SoeCompanyTag>(company).m_Building != building)
            {
                em.SetComponentData(company, SoeCompanyTag.CreateDefault(building));
            }
        }

        internal static void ClearCompanyTag(EntityManager em, Entity company, Entity building)
        {
            if (company != Entity.Null && em.Exists(company) && em.HasComponent<SoeCompanyTag>(company)
                && em.GetComponentData<SoeCompanyTag>(company).m_Building == building)
            {
                em.RemoveComponent<SoeCompanyTag>(company);
            }
        }

        /// <summary>
        /// 读取公司原版现金余额（DynamicBuffer&lt;Resources&gt; 中的 Resource.Money）。
        /// </summary>
        public static bool TryGetCompanyCash(EntityManager em, Entity company, out int cash)
        {
            cash = 0;
            if (company == Entity.Null || !em.Exists(company) || em.HasComponent<Deleted>(company))
                return false;
            if (!em.HasBuffer<Resources>(company))
                return false;

            DynamicBuffer<Resources> resources = em.GetBuffer<Resources>(company, true);
            cash = EconomyUtils.GetResources(Resource.Money, resources);
            return true;
        }
    }
}
