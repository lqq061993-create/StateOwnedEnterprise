using Colossal.Serialization.Entities;
using Colossal.UI.Binding;
using Game;
using Game.Buildings;
using Game.Common;
using Game.Companies;
using Game.UI.InGame;
using StateOwnedEnterprise.Logic;
using Unity.Entities;
using UnityEngine.Scripting;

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
    /// 建筑选中面板（SelectedInfoPanel）中间件区块：
    /// 全部写出扁平基础类型字段（避免嵌套 Entity TypeBegin/TypeEnd 引发 Cohtml 原生崩溃），
    /// 并覆写 OnGamePreload 防止切档残留。
    /// </summary>
    [Preserve]
    public partial class SoeSelectedInfoSection : InfoSectionBase
    {
        protected override string group => "StateOwnedEnterprise";

        private int m_BuildingIndex;
        private int m_BuildingVersion;
        private int m_CompanyIndex;
        private int m_CompanyVersion;
        private bool m_IsOwned;
        private bool m_CanConvert;
        private bool m_HasCompany;
        private int m_CompanyCash;
        private long m_Balance;
        private long m_Reserve;
        private long m_Arrears;
        private byte m_DividendRate;
        private ushort m_DaysInLoss;
        private int m_WorkerCount;
        private int m_MaxWorkers;
        private int m_CustomMaxWorkers;
        private int m_ProtectedCount;

        private SoeSelectedSnapshot m_PendingSnap;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_InfoUISystem.AddMiddleSection(this);
        }

        protected override void OnGamePreload(Purpose purpose, GameMode mode)
        {
            base.OnGamePreload(purpose, mode);
            visible = false;
            Reset();
        }

        protected override void Reset()
        {
            m_BuildingIndex = 0;
            m_BuildingVersion = 0;
            m_CompanyIndex = 0;
            m_CompanyVersion = 0;
            m_IsOwned = false;
            m_CanConvert = false;
            m_HasCompany = false;
            m_CompanyCash = 0;
            m_Balance = 0L;
            m_Reserve = 0L;
            m_Arrears = 0L;
            m_DividendRate = 0;
            m_DaysInLoss = 0;
            m_WorkerCount = 0;
            m_MaxWorkers = 0;
            m_CustomMaxWorkers = 0;
            m_ProtectedCount = 0;
            m_PendingSnap = default;
        }

        protected override void OnPreUpdate()
        {
            base.OnPreUpdate();
            if (TryInspectEntity(EntityManager, selectedEntity, out SoeSelectedSnapshot snap))
            {
                if (!visible
                    || snap.Building.Index != m_BuildingIndex
                    || snap.Building.Version != m_BuildingVersion
                    || snap.Company.Index != m_CompanyIndex
                    || snap.Company.Version != m_CompanyVersion
                    || snap.IsOwned != m_IsOwned
                    || snap.CanConvert != m_CanConvert
                    || snap.HasCompany != m_HasCompany
                    || snap.CompanyCash != m_CompanyCash
                    || snap.Balance != m_Balance
                    || snap.Reserve != m_Reserve
                    || snap.Arrears != m_Arrears
                    || snap.DividendRate != m_DividendRate
                    || snap.DaysInLoss != m_DaysInLoss
                    || snap.WorkerCount != m_WorkerCount
                    || snap.MaxWorkers != m_MaxWorkers
                    || snap.CustomMaxWorkers != m_CustomMaxWorkers
                    || snap.ProtectedCount != m_ProtectedCount)
                {
                    RequestUpdate();
                    m_InfoUISystem?.SetDirty();
                }
            }
            else if (visible)
            {
                RequestUpdate();
                m_InfoUISystem?.SetDirty();
            }
        }

        [Preserve]
        protected override void OnUpdate()
        {
            visible = TryInspectEntity(EntityManager, selectedEntity, out m_PendingSnap);
        }

        protected override void OnProcess()
        {
            m_BuildingIndex = m_PendingSnap.Building.Index;
            m_BuildingVersion = m_PendingSnap.Building.Version;
            m_CompanyIndex = m_PendingSnap.Company.Index;
            m_CompanyVersion = m_PendingSnap.Company.Version;
            m_IsOwned = m_PendingSnap.IsOwned;
            m_CanConvert = m_PendingSnap.CanConvert;
            m_HasCompany = m_PendingSnap.HasCompany;
            m_CompanyCash = m_PendingSnap.CompanyCash;
            m_Balance = m_PendingSnap.Balance;
            m_Reserve = m_PendingSnap.Reserve;
            m_Arrears = m_PendingSnap.Arrears;
            m_DividendRate = m_PendingSnap.DividendRate;
            m_DaysInLoss = m_PendingSnap.DaysInLoss;
            m_WorkerCount = m_PendingSnap.WorkerCount;
            m_MaxWorkers = m_PendingSnap.MaxWorkers;
            m_CustomMaxWorkers = m_PendingSnap.CustomMaxWorkers;
            m_ProtectedCount = m_PendingSnap.ProtectedCount;
        }

        public override void OnWriteProperties(IJsonWriter writer)
        {
            writer.PropertyName("buildingIndex");
            writer.Write(m_BuildingIndex);
            writer.PropertyName("buildingVersion");
            writer.Write(m_BuildingVersion);
            writer.PropertyName("companyIndex");
            writer.Write(m_CompanyIndex);
            writer.PropertyName("companyVersion");
            writer.Write(m_CompanyVersion);
            writer.PropertyName("isOwned");
            writer.Write(m_IsOwned);
            writer.PropertyName("canConvert");
            writer.Write(m_CanConvert);
            writer.PropertyName("hasCompany");
            writer.Write(m_HasCompany);
            writer.PropertyName("companyCash");
            writer.Write(m_CompanyCash);
            writer.PropertyName("balance");
            writer.Write(SoeUISystem.AmountText(m_Balance));
            writer.PropertyName("reserve");
            writer.Write(SoeUISystem.AmountText(m_Reserve));
            writer.PropertyName("arrears");
            writer.Write(SoeUISystem.AmountText(m_Arrears));
            writer.PropertyName("dividendRate");
            writer.Write((int)m_DividendRate);
            writer.PropertyName("daysInLoss");
            writer.Write((int)m_DaysInLoss);
            writer.PropertyName("workerCount");
            writer.Write(m_WorkerCount);
            writer.PropertyName("maxWorkers");
            writer.Write(m_MaxWorkers);
            writer.PropertyName("customMaxWorkers");
            writer.Write(m_CustomMaxWorkers);
            writer.PropertyName("protectedCount");
            writer.Write(m_ProtectedCount);
        }

        internal static bool TryInspectEntity(EntityManager em, Entity selected, out SoeSelectedSnapshot snap)
        {
            snap = default;
            if (selected == Entity.Null || !em.Exists(selected) || em.HasComponent<Deleted>(selected)
                || em.HasComponent<Destroyed>(selected) || em.HasComponent<Game.Objects.UnderConstruction>(selected))
                return false;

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

            if (SoeCompanyLookup.IsOperatingCompany(em, selected, out Entity compBuilding))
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
                if (renter != Entity.Null && SoeCompanyLookup.IsOperatingCompany(em, renter, out _))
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
            snap.Arrears = owned.m_Arrears;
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
            if (company != Entity.Null && em.Exists(company) && !em.HasComponent<Deleted>(company))
            {
                if (em.HasBuffer<Employee>(company))
                    snap.WorkerCount = em.GetBuffer<Employee>(company, true).Length;
                if (em.HasComponent<WorkProvider>(company))
                    snap.MaxWorkers = em.GetComponentData<WorkProvider>(company).m_MaxWorkers;
            }

            if (building != Entity.Null && em.Exists(building) && !em.HasComponent<Deleted>(building))
            {
                if (em.HasComponent<SoeEnterpriseEmployment>(building))
                    snap.CustomMaxWorkers = em.GetComponentData<SoeEnterpriseEmployment>(building).m_CustomMaxWorkers;
                if (em.HasBuffer<SoeProtectedEmployee>(building))
                    snap.ProtectedCount = em.GetBuffer<SoeProtectedEmployee>(building, true).Length;
            }
        }
    }
}
