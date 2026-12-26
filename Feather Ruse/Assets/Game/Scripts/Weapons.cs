using UnityEngine;

public enum Weapon : byte { None, Pistol, Rocket, Sniper }

/// <summary>How one gun behaves. Damage is out of 100 health.</summary>
public class WeaponSpec
{
    public string Name;
    public float Damage, FarDamage, NearRange, Range;
    /// <summary>Seconds between shots, and to reload.</summary>
    public float Interval, Reload;
    public int Clip;
    /// <summary>Extra rounds in one pickup beyond the loaded clip, and the most a bird can carry. A clip that never runs out has 0.</summary>
    public int Pickup, Most;
    /// <summary>Degrees off the aim, from the hip and zoomed in.</summary>
    public float Spread, ZoomSpread;
    public float ZoomView;
    /// <summary>Degrees the view jumps up.</summary>
    public float Kick;
    public bool Scope;
}

/// <summary>The three guns. The one place to tune them.</summary>
public static class Weapons
{
    public const float MaxHealth = 100f;
    public const float DrawSeconds = 0.35f;
    public const float RocketSpeed = 27f, BlastRadius = 4.6f, BlastEdge = 18f;

    static readonly WeaponSpec[] all =
    {
        new() { Name = "Hidden" },
        new() { Name = "Pistol", Damage = 26f, FarDamage = 12f, NearRange = 16f, Range = 70f, Interval = 0.2f, Reload = 1.2f, Clip = 12,
            Spread = 0.8f, ZoomSpread = 0.3f, ZoomView = 38f, Kick = 0.7f },
        new() { Name = "Rocket launcher", Damage = 95f, FarDamage = 95f, NearRange = 200f, Range = 200f, Interval = 0.4f, Reload = 1.7f, Clip = 1, Pickup = 3, Most = 5,
            Spread = 0.4f, ZoomSpread = 0.2f, ZoomView = 38f, Kick = 3.2f },
        new() { Name = "Sniper", Damage = 100f, FarDamage = 100f, NearRange = 200f, Range = 200f, Interval = 0.4f, Reload = 1.3f, Clip = 1, Pickup = 5, Most = 10,
            Spread = 4f, ZoomSpread = 0f, ZoomView = 13f, Kick = 2.4f, Scope = true },
    };

    public static WeaponSpec Of(Weapon w) => all[(int)w];

    public static float DamageAt(Weapon w, float distance)
    {
        WeaponSpec s = Of(w);
        return Mathf.Lerp(s.Damage, s.FarDamage, Mathf.InverseLerp(s.NearRange, s.NearRange * 2.5f, distance));
    }
}

/// <summary>
/// The guns one player or rival carries: which is out, what is loaded, and when it can fire. The machine that pulls the
/// trigger runs this. The host keeps its own copy for joined players and checks their shots against it.
/// </summary>
public class Arsenal
{
    readonly int[] loaded = new int[4], spare = new int[4];
    float readyAt, reloadedAt, allowedAt;

    /// <summary>The gun that is out, or None while hidden.</summary>
    public Weapon Held { get; private set; }
    /// <summary>What to draw when the trigger is pulled while hidden.</summary>
    public Weapon Last { get; private set; } = Weapon.Pistol;
    public bool Reloading => reloadedAt > 0f;
    /// <summary>0 to 1 while reloading.</summary>
    public float ReloadProgress => Reloading ? 1f - Mathf.Clamp01((reloadedAt - Time.time) / Weapons.Of(Held).Reload) : 0f;

    public int Loaded(Weapon w) => loaded[(int)w];
    public int Total(Weapon w) => loaded[(int)w] + spare[(int)w];
    public bool Has(Weapon w) => w is Weapon.None or Weapon.Pistol || Total(w) > 0;

    public Arsenal() => Reset();

    public void Reset()
    {
        Held = Weapon.None;
        Last = Weapon.Pistol;
        reloadedAt = readyAt = allowedAt = 0f;
        for (int i = 0; i < 4; i++) loaded[i] = spare[i] = 0;
        loaded[(int)Weapon.Pistol] = Weapons.Of(Weapon.Pistol).Clip;
    }

    /// <summary>Set the limited ammunition to what the host says it is.</summary>
    public void SetTotal(Weapon w, int total)
    {
        if (total == Total(w)) return;
        bool busy = Held == w && Reloading;
        loaded[(int)w] = busy ? 0 : Mathf.Min(total, Mathf.Max(loaded[(int)w], Weapons.Of(w).Clip));
        spare[(int)w] = total - loaded[(int)w];
        if (!Has(Held)) Select(Weapon.Pistol);
    }

    public void PickUp(Weapon w) => SetTotal(w, Mathf.Min(Weapons.Of(w).Most, Total(w) + Weapons.Of(w).Pickup));

    public bool Select(Weapon w)
    {
        if (w == Held || !Has(w)) return false;
        Held = w;
        if (w != Weapon.None) Last = w;
        reloadedAt = 0f;
        readyAt = Time.time + Weapons.DrawSeconds;
        if (w != Weapon.None && loaded[(int)w] == 0) Reload();
        return true;
    }

    public bool Reload()
    {
        WeaponSpec s = Weapons.Of(Held);
        int i = (int)Held;
        if (Held == Weapon.None || Reloading || loaded[i] >= s.Clip || Held != Weapon.Pistol && spare[i] == 0) return false;
        reloadedAt = Mathf.Max(Time.time, readyAt) + s.Reload;
        return true;
    }

    /// <summary>Call every frame. True on the frame a reload begins by itself.</summary>
    public bool Tick()
    {
        int i = (int)Held;
        if (Reloading && Time.time >= reloadedAt)
        {
            reloadedAt = 0f;
            int need = Weapons.Of(Held).Clip - loaded[i];
            if (Held != Weapon.Pistol) spare[i] -= need = Mathf.Min(need, spare[i]);
            loaded[i] += need;
        }
        if (Held == Weapon.None || loaded[i] > 0) return false;
        if (Has(Held)) return Time.time >= readyAt && Reload();
        if (Time.time >= readyAt) Select(Weapon.Pistol); // the last rocket or round is gone
        return false;
    }

    public bool CanFire => Held != Weapon.None && !Reloading && Time.time >= readyAt && loaded[(int)Held] > 0;

    public bool TryFire()
    {
        if (!CanFire) return false;
        loaded[(int)Held]--;
        readyAt = Time.time + Weapons.Of(Held).Interval;
        return true;
    }

    /// <summary>Host side check of a joined player's shot: they own that gun, have rounds, and are not firing faster than it can.</summary>
    public bool Accept(Weapon w)
    {
        if (w == Weapon.None || !Has(w)) return false;
        WeaponSpec s = Weapons.Of(w);
        if (Time.time < allowedAt - 0.3f) return false; // late packets bunch up, so allow some slack
        allowedAt = Mathf.Max(Time.time, allowedAt) + (s.Clip == 1 ? s.Reload : s.Interval) * 0.95f;
        Held = w;
        if (w != Weapon.Pistol) SetTotal(w, Total(w) - 1);
        return true;
    }
}
