using Game.Buildings;
using Game.Common;
using Game.Companies;
using Game.Objects;
using Game.Tools;
using StateOwnedEnterprise.Logic;
using Unity.Entities;

namespace StateOwnedEnterprise.Systems
{
    internal struct SoeSelectedSnapshot
    {
        public Entity Building;
        public Entity Company;
        public bool IsOwned;
        public bool CanConvert;
        public bool HasCompany;
        public int CompanyCash;
        public long Balance;
        public long Reserve;
        public long Arrears;
        public byte DividendRate;
        public ushort DaysInLoss;
        public int WorkerCount;
        public int MaxWorkers;
        public int CustomMaxWorkers;
        public int ProtectedCount;
    }

    /// <summary>
    /// 只读建筑/企业选中快照检查器：
    /// 不继承 InfoSectionBase、不向 SelectedInfoUISystem.AddMiddleSection 注册，
    /// 彻底脱离原生 RawValueBinding/InfoSectionBase.Write -> cohtmlNativePINVOKE.TypeEnd 崩溃路径；
    /// 数据经 SoeUISystem 的纯字符串 ValueBinding(selectedBuildingJson) 安全推送到前端。
    /// </summary>
    internal static class SoeBuildingInspector
    {
        internal static bool TryInspectEntity(EntityManager em, Entity selected, out SoeSelectedSnapshot snap)
        {
            snap = default;
            if (selected == Entity.Null || !em.Exists(selected) || em.HasComponent<Deleted>(selected)
                || em.HasComponent<Destroyed>(selected) || em.HasComponent<UnderConstruction>(selected)
                || em.HasComponent<Temp>(selected))
            {
                return false;
            }

            if (em.HasComponent<Building>(selected) && em.HasComponent<SoeBuildingOwned>(selected))
            {
                SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(selected);
                Entity company = owned.m_Company;
                if (!SoeCompanyLookup.IsOperatingCompany(em, company, out Entity prop) || prop != selected)
                {
                    company = SoeCompanyLookup.FindCompanyOfBuilding(em, selected);
                }
                FillOwnedSnapshot(em, selected, company, owned, ref snap);
                return true;
            }

            if (SoeCompanyLookup.IsOperatingCompany(em, selected, out Entity compBuilding)
                && !em.HasComponent<Temp>(compBuilding)
                && !em.HasComponent<Destroyed>(compBuilding))
            {
                if (em.HasComponent<SoeBuildingOwned>(compBuilding))
                {
                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(compBuilding);
                    FillOwnedSnapshot(em, compBuilding, selected, owned, ref snap);
                }
                else
                {
                    snap.Building = compBuilding;
                    snap.Company = selected;
                    snap.IsOwned = false;
                    snap.CanConvert = true;
                    snap.HasCompany = SoeCompanyLookup.TryGetCompanyCash(em, selected, out int cash);
                    snap.CompanyCash = cash;
                    FillEmploymentStats(em, compBuilding, selected, ref snap);
                }
                return true;
            }

            if (em.HasComponent<Building>(selected))
            {
                Entity renter = SoeCompanyLookup.FindCompanyOfBuilding(em, selected);
                if (renter != Entity.Null && !em.HasComponent<Temp>(renter) && SoeCompanyLookup.IsOperatingCompany(em, renter, out _))
                {
                    snap.Building = selected;
                    snap.Company = renter;
                    snap.IsOwned = false;
                    snap.CanConvert = true;
                    snap.HasCompany = SoeCompanyLookup.TryGetCompanyCash(em, renter, out int cash);
                    snap.CompanyCash = cash;
                    FillEmploymentStats(em, selected, renter, ref snap);
                    return true;
                }
            }

            return false;
        }

        private static void FillOwnedSnapshot(
            EntityManager em,
            Entity building,
            Entity company,
            SoeBuildingOwned owned,
            ref SoeSelectedSnapshot snap)
        {
            snap.Building = building;
            snap.Company = company;
            snap.IsOwned = true;
            snap.CanConvert = false;
            snap.HasCompany = SoeCompanyLookup.TryGetCompanyCash(em, company, out int cash);
            snap.CompanyCash = cash;
            snap.Balance = owned.m_Balance;
            snap.Reserve = DividendMath.ComputeMonthlyReserve(owned.m_LastMonthWage, owned.m_LastPeriodCost);
            snap.Arrears = SoeWageDebt.Outstanding(em, building, owned.m_Arrears);
            snap.DividendRate = owned.m_DividendRate;
            snap.DaysInLoss = owned.m_DaysInLoss;
            FillEmploymentStats(em, building, company, ref snap);
        }

        internal static void FillEmploymentStats(
            EntityManager em,
            Entity building,
            Entity company,
            ref SoeSelectedSnapshot snap)
        {
            if (company != Entity.Null && em.Exists(company) && !em.HasComponent<Deleted>(company) && !em.HasComponent<Temp>(company))
            {
                if (em.HasBuffer<Employee>(company))
                    snap.WorkerCount = em.GetBuffer<Employee>(company, true).Length;
                if (em.HasComponent<WorkProvider>(company))
                    snap.MaxWorkers = em.GetComponentData<WorkProvider>(company).m_MaxWorkers;
            }

            if (building != Entity.Null && em.Exists(building) && !em.HasComponent<Deleted>(building) && !em.HasComponent<Temp>(building))
            {
                if (em.HasComponent<SoeEnterpriseEmployment>(building))
                    snap.CustomMaxWorkers = em.GetComponentData<SoeEnterpriseEmployment>(building).m_CustomMaxWorkers;
                if (em.HasBuffer<SoeProtectedEmployee>(building))
                    snap.ProtectedCount = em.GetBuffer<SoeProtectedEmployee>(building, true).Length;
            }
        }
    }
}
