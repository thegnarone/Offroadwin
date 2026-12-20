using UnityEngine;

namespace Offroad.Vehicle.Parts.Looks
{
    /// <summary>
    /// The proper tyre-and-rim look for a wheel on a vehicle: the same mesh as the loose wheel (tread, sidewall,
    /// rim, nuts), centred on the wheel's spinning pivot with its outer face turned outward. Visual only.
    /// To use it, VehicleFactory.MakeWheel can call Fit(pivot, wspec, condition, outward) in place of its three
    /// primitive cylinders.
    /// </summary>
    public static class WheelLooks
    {
        public static GameObject Fit(Transform pivot, PartSpec wspec, float condition, float outward)
        {
            var size = TyreCatalog.Sizes[Mathf.Clamp(wspec.wheel.tyreSize, 0, TyreCatalog.Sizes.Length - 1)];
            var look = Offroad.Salvage.PartLooks.Make(wspec.id, condition);
            foreach (var c in look.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            look.transform.SetParent(pivot, false);
            // The loose wheel stands on y 0 with its outer face toward -x: lift its middle onto the axle, and turn
            // it round on the right-hand side so the face looks out.
            look.transform.localRotation = outward > 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            look.transform.localPosition = look.transform.localRotation * new Vector3(0f, -size.Radius, 0f);
            return look;
        }
    }
}
