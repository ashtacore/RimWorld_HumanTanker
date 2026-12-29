using System;

namespace HumanTanker.Core;

public readonly record struct TankAllocationPlan(int AddToChamberA, int AddToChamberB)
{
    public int TotalAdded => AddToChamberA + AddToChamberB;
}

public static class DualTankAllocator
{
    public static TankAllocationPlan PlanInsertion(
        bool isDualTank,
        bool chambersLinked,
        float totalCapacityLiters,
        float capacityLimitFraction,
        string liquidDefName,
        float itemBaseMass,
        int requestedCount,
        string? chamberALiquid,
        float chamberAStoredLiters,
        string? chamberBLiquid,
        float chamberBStoredLiters)
    {
        if (requestedCount <= 0 || string.IsNullOrEmpty(liquidDefName) || totalCapacityLiters <= 0f)
        {
            return new TankAllocationPlan(0, 0);
        }

        float limit = Math.Clamp(float.IsFinite(capacityLimitFraction) ? capacityLimitFraction : 1f, 0f, 1f);
        float maxTotalLiters = totalCapacityLiters * limit;
        if (maxTotalLiters <= 0f)
        {
            return new TankAllocationPlan(0, 0);
        }

        float unitLiters = TankMath.ComputeUnitLiters(itemBaseMass);
        float storedA = MathF.Max(0f, chamberAStoredLiters);
        float storedB = MathF.Max(0f, chamberBStoredLiters);

        if (!isDualTank)
        {
            if (!ChamberMatches(chamberALiquid, storedA, liquidDefName))
            {
                return new TankAllocationPlan(0, 0);
            }

            float remaining = MathF.Max(0f, maxTotalLiters - storedA);
            int canAdd = Math.Min(requestedCount, TankMath.ComputeMaxUnitsForCapacity(remaining, unitLiters));
            return new TankAllocationPlan(canAdd, 0);
        }

        if (chambersLinked)
        {
            if (!ChamberMatches(chamberALiquid, storedA, liquidDefName)
                || !ChamberMatches(chamberBLiquid, storedB, liquidDefName))
            {
                return new TankAllocationPlan(0, 0);
            }

            float remainingTotal = MathF.Max(0f, maxTotalLiters - (storedA + storedB));
            int canAddTotal = Math.Min(requestedCount, TankMath.ComputeMaxUnitsForCapacity(remainingTotal, unitLiters));
            return new TankAllocationPlan(canAddTotal, 0);
        }

        float perChamberMax = maxTotalLiters * 0.5f;
        int remainingReq = requestedCount;
        int addA = 0;
        int addB = 0;

        bool aHasSame = storedA > 0f && string.Equals(chamberALiquid, liquidDefName, StringComparison.Ordinal);
        bool bHasSame = storedB > 0f && string.Equals(chamberBLiquid, liquidDefName, StringComparison.Ordinal);

        if (aHasSame || bHasSame)
        {
            if (aHasSame)
            {
                addA = Math.Min(remainingReq, TankMath.ComputeMaxUnitsForCapacity(MathF.Max(0f, perChamberMax - storedA), unitLiters));
                remainingReq -= addA;
            }

            if (bHasSame && remainingReq > 0)
            {
                addB = Math.Min(remainingReq, TankMath.ComputeMaxUnitsForCapacity(MathF.Max(0f, perChamberMax - storedB), unitLiters));
            }

            return new TankAllocationPlan(addA, addB);
        }

        if (storedA <= 0f)
        {
            addA = Math.Min(remainingReq, TankMath.ComputeMaxUnitsForCapacity(perChamberMax, unitLiters));
            return new TankAllocationPlan(addA, 0);
        }

        if (storedB <= 0f)
        {
            addB = Math.Min(remainingReq, TankMath.ComputeMaxUnitsForCapacity(perChamberMax, unitLiters));
            return new TankAllocationPlan(0, addB);
        }

        return new TankAllocationPlan(0, 0);
    }

    private static bool ChamberMatches(string? existingLiquid, float storedLiters, string incomingLiquid)
    {
        return storedLiters <= 0f
            || string.IsNullOrEmpty(existingLiquid)
            || string.Equals(existingLiquid, incomingLiquid, StringComparison.Ordinal);
    }
}
