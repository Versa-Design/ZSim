#nullable enable
namespace ZSim.Core.Trainer
{
    /// <summary>
    /// The ZBike generation the trainer commands are for. The device layer maps its own model/capability data
    /// (capability aeroHalfFactor) onto this. Here it decides one thing: how the firmware turns the
    /// FTMS wind resistance coefficient Cw (0.01 kg/m units) into the K of its aero force F = K (v + w)^2.
    /// </summary>
    /// <remarks>
    /// <para><see cref="Infinity"/>: K = 0.5 x Cw x 0.01. Cw is rho x CdA as FTMS defines it, so the app sends
    /// Cw = 100 x rho x CdA in wire units (0.320 m2 at sea level gives 39). An FTMS-conformant trainer follows
    /// the same rule.</para>
    /// <para><see cref="ZBike20"/>: K = Cw x 0.01. The 2.0 firmware stores the wire value
    /// directly as K and leaves out the 1/2 of the drag equation, so the same byte gives twice the Infinity's drag
    /// (the Infinity fixed this). The app therefore sends half: Cw = 50 x rho x CdA
    /// (0.320 m2 at sea level gives 20), so that K is again 0.5 x rho x CdA.</para>
    /// </remarks>
    public enum BikeGeneration
    {
        Infinity = 0,
        ZBike20 = 1,
    }
}
