using Colossal.UI.Binding;
using Game.Buildings;
using Game.Common;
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
        public long Balance;
        public long Reserve;
        public long Arrears;
        public byte DividendRate;
        public ushort DaysInLoss;
    }

    /// <summary>
    /// 建筑选中面板（SelectedInfoPanel）中间件区块：显示当前选中经营建筑/国企的状态并支持一键转换。
    /// </summary>
    [Preserve]
    public partial class SoeSelectedInfoSection : InfoSectionBase
    {
        protected override string group => "StateOwnedEnterprise";

        private Entity m_Building;
        private Entity m_Company;
        private bool m_IsOwned;
        private bool m_CanConvert;
        private long m_Balance;
        private long m_Reserve;
        private long m_Arrears;
        private byte m_DividendRate;
        private ushort m_DaysInLoss;

        private SoeSelectedSnapshot m_PendingSnap;

        [Preserve]
        protected override void OnCreate()
        {
            base.OnCreate();
            m_InfoUISystem.AddMiddleSection(this);
        }

        protected override void Reset()
        {
            m_Building = Entity.Null;
            m_Company = Entity.Null;
            m_IsOwned = false;
            m_CanConvert = false;
            m_Balance = 0L;
            m_Reserve = 0L;
            m_Arrears = 0L;
            m_DividendRate = 0;
            m_DaysInLoss = 0;
            m_PendingSnap = default;
        }

        protected override void OnPreUpdate()
        {
            base.OnPreUpdate();
            if (TryInspectEntity(EntityManager, selectedEntity, out SoeSelectedSnapshot snap))
            {
                if (!visible
                    || snap.Building != m_Building
                    || snap.Company != m_Company
                    || snap.IsOwned != m_IsOwned
                    || snap.CanConvert != m_CanConvert
                    || snap.Balance != m_Balance
                    || snap.Reserve != m_Reserve
                    || snap.Arrears != m_Arrears
                    || snap.DividendRate != m_DividendRate
                    || snap.DaysInLoss != m_DaysInLoss)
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
            m_Building = m_PendingSnap.Building;
            m_Company = m_PendingSnap.Company;
            m_IsOwned = m_PendingSnap.IsOwned;
            m_CanConvert = m_PendingSnap.CanConvert;
            m_Balance = m_PendingSnap.Balance;
            m_Reserve = m_PendingSnap.Reserve;
            m_Arrears = m_PendingSnap.Arrears;
            m_DividendRate = m_PendingSnap.DividendRate;
            m_DaysInLoss = m_PendingSnap.DaysInLoss;
        }

        public override void OnWriteProperties(IJsonWriter writer)
        {
            writer.PropertyName("building");
            writer.Write(m_Building);
            writer.PropertyName("company");
            writer.Write(m_Company);
            writer.PropertyName("isOwned");
            writer.Write(m_IsOwned);
            writer.PropertyName("canConvert");
            writer.Write(m_CanConvert);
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
        }

        internal static bool TryInspectEntity(EntityManager em, Entity selected, out SoeSelectedSnapshot snap)
        {
            snap = default;
            if (selected == Entity.Null || !em.Exists(selected) || em.HasComponent<Deleted>(selected))
                return false;

            if (em.HasComponent<Building>(selected) && em.HasComponent<SoeBuildingOwned>(selected))
            {
                SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(selected);
                snap.Building = selected;
                snap.Company = owned.m_Company;
                snap.IsOwned = true;
                snap.CanConvert = false;
                snap.Balance = owned.m_Balance;
                snap.Reserve = DividendMath.ComputeMonthlyReserve(owned.m_LastMonthWage, owned.m_LastPeriodCost);
                snap.Arrears = owned.m_Arrears;
                snap.DividendRate = owned.m_DividendRate;
                snap.DaysInLoss = owned.m_DaysInLoss;
                return true;
            }

            if (SoeCompanyLookup.IsOperatingCompany(em, selected, out Entity compBuilding))
            {
                snap.Building = compBuilding;
                snap.Company = selected;
                if (em.HasComponent<SoeBuildingOwned>(compBuilding))
                {
                    SoeBuildingOwned owned = em.GetComponentData<SoeBuildingOwned>(compBuilding);
                    snap.IsOwned = true;
                    snap.CanConvert = false;
                    snap.Balance = owned.m_Balance;
                    snap.Reserve = DividendMath.ComputeMonthlyReserve(owned.m_LastMonthWage, owned.m_LastPeriodCost);
                    snap.Arrears = owned.m_Arrears;
                    snap.DividendRate = owned.m_DividendRate;
                    snap.DaysInLoss = owned.m_DaysInLoss;
                }
                else
                {
                    snap.IsOwned = false;
                    snap.CanConvert = true;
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
                    return true;
                }
            }

            return false;
        }
    }
}
