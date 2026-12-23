using System;
using EFT;
using EFT.HealthSystem;

namespace CharacterBridge;

// Lifetime is the bound rig, never the role profile. A pooled body can change
// health controller without changing its renderer. Do not reuse damage across owners.
internal sealed class PlayerEyes : IDisposable
{
    readonly Player player;
    internal Player Player => player;
    readonly Action<string> report;
    IHealthController owner;
    readonly Action<EBodyPart,float,EFT.Ballistics.DamageInfo> onHit;
    float impulse;
    bool limited, disabled;

    internal PlayerEyes(Player player, Action<string> report)
    {
        this.player = player;
        this.report = report;
        onHit = Hit;
    }

    void Hit(EBodyPart _, float amount, EFT.Ballistics.DamageInfo info)
    {
        if (owner != null && amount > impulse && amount < 10000) impulse = amount;
    }

    internal static float Fraction(float value) => float.IsFinite(value) ? Math.Clamp(value, 0, 1) : 1;

    internal EyeSignals Read()
    {
        var input = EyeSignals.Rest;
        if (disabled) return input;
        try
        {
            var health = player ? player.HealthController : null;
            if (health != null && !health.IsAlive) health = null;
            if (health?.Pointer != owner?.Pointer)
            {
                Release();
                if (health != null)
                {
                    health.ApplyDamageEvent += onHit;
                    owner = health;
                }
            }
            if (owner == null) return input;
            input.damage = impulse;
            impulse = 0;
            input.aiming = player.HandsController?.IsAiming == true || player.ProceduralWeaponAnimation?.IsAiming == true;
            input.sprinting = player.IsSprintEnabled;
            if (limited) return input;
            ReadVitals(ref input);
        }
        catch (Exception error)
        {
            Dispose();
            report?.Invoke("Eye input unavailable for this player: " + error.Message);
        }
        return input;
    }

    void ReadVitals(ref EyeSignals input)
    {
        try
        {
            var body = player.Physical;
            if (body != null)
            {
                input.exhausted = body.Exhausted;
                if (body.StaminaCapacity > 0 && body.Stamina is { } stamina)
                    input.stamina = Fraction(stamina.NormalValue);
            }
            var water = owner.Hydration;
            var energy = owner.Energy;
            if (water.Maximum > 0) input.water = Fraction(water.Normalized);
            if (energy.Maximum > 0) input.energy = Fraction(energy.Normalized);
        }
        catch (Exception error) when (error is NotSupportedException or NotImplementedException)
        {
            limited = true;
        }
    }

    void Release()
    {
        var previous = owner;
        owner = null;
        impulse = 0;
        limited = false;
        if (previous != null) previous.ApplyDamageEvent -= onHit;
    }

    public void Dispose()
    {
        disabled = true;
        try { Release(); }
        catch (Exception error) { report?.Invoke("Eye input release: " + error.Message); }
    }
}
