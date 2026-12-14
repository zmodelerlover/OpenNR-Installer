// mochizuki's RX 7000 and RX 6000 networks on the OptiScaler route: the mochizuki tile as an opt-in, on an RX 7000
// (mochizuki-rdna3) or RX 6000 (mochizuki-rdna2) card, where the OptiScaler version chosen carries that network. Ticked,
// mochizuki goes in with it as it does on an RX 9000; unticked, nothing of mochizuki goes in, as on any card it does not
// run on. Selected() leaves each component out of every other install, so nothing of it is downloaded there. On the
// ReShade routes the same, from add-on v0.8.0 on.

using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    /// <summary>Whether this OptiScaler version brings the RX 7000 network beside mochizuki.</summary>
    private static bool CarriesMochizukiRdna3(ComponentRelease opti) =>
        CarriesMochizuki(opti) && opti.Components.ContainsKey(PayloadManifest.MochizukiRdna3Component);

    /// <summary>Whether the tile offers it here: the OptiScaler route at a version that carries the RX 7000 network, or
    /// an add-on that runs it (<see cref="Fp16Addon"/>), on an RX 7000 card.</summary>
    private bool OffersMochizukiRdna3(GameCard card) =>
        Session.Machine?.Rx7000 == true && (card.Entry.Preset.IsOptiScaler()
            ? _version?.Opti is { } opti && CarriesMochizukiRdna3(opti)
            : AddonCarries(card, PayloadManifest.MochizukiRdna3Component));

    /// <summary>Whether an install from this sheet brings it: ticked, or with nothing said on this machine, what the
    /// folder holds -- so a game added again does not lose it on the next update.</summary>
    private bool WantsMochizukiRdna3(GameCard card) =>
        OffersMochizukiRdna3(card) && (card.Entry.MochizukiRdna3 ?? (OperatingSystem.IsLinux() || Work.HasMochizukiRdna3(TargetFor(card))));

    /// <summary>Whether this OptiScaler version brings the RX 6000 network beside mochizuki.</summary>
    private static bool CarriesMochizukiRdna2(ComponentRelease opti) =>
        CarriesMochizuki(opti) && opti.Components.ContainsKey(PayloadManifest.MochizukiRdna2Component);

    /// <summary>As <see cref="OffersMochizukiRdna3"/>, on an RX 6000 card.</summary>
    private bool OffersMochizukiRdna2(GameCard card) =>
        Session.Machine?.Rx6000 == true && (card.Entry.Preset.IsOptiScaler()
            ? _version?.Opti is { } opti && CarriesMochizukiRdna2(opti)
            : AddonCarries(card, PayloadManifest.MochizukiRdna2Component));

    /// <summary>The first add-on that runs mochizuki's RX 7000 and RX 6000 networks; older ones run it on RX 9000 only.</summary>
    private static readonly Version Fp16Addon = new(0, 8, 0);

    /// <summary>Whether the add-on version chosen runs this network and the payload has it beside mochizuki.</summary>
    private bool AddonCarries(GameCard card, string network) =>
        card.Entry.Preset != Preset.FiveM && Session.Manifest is { } manifest && Versioned(manifest) is var versioned
        && AddonVersion(card, versioned) >= Fp16Addon && versioned.Has(network)
        && versioned.Has(PayloadManifest.MochizukiComponent) && versioned.Has(PayloadManifest.MochizukiModelComponent);

    /// <summary>As <see cref="WantsMochizukiRdna3"/>, for the RX 6000 network.</summary>
    private bool WantsMochizukiRdna2(GameCard card) =>
        OffersMochizukiRdna2(card) && (card.Entry.MochizukiRdna2 ?? (OperatingSystem.IsLinux() || Work.HasMochizukiRdna2(TargetFor(card))));

    /// <summary>A Radeon read as neither RX 9000 nor RX 7000: RX 6000 and older, where danielblnc 0.8.0 is not offered
    /// (Work.RuntimeOffer). Unknown counts as not.</summary>
    private bool BeforeRdna3 => Session.Machine is { LooksLikeRadeon: true, Rdna4: false, Rx7000: false };
}
