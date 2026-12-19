using UnityEngine;

/// <summary>
/// 程序化合成音效：运行时用 PCM 波形生成 AudioClip，不依赖任何音频资源文件。
/// 目前提供：僵尸受击（普通 / 爆头变体）、玩家受击。
/// 全部为 2D 音效（spatialBlend = 0），首次播放时懒创建并缓存。
/// </summary>
public static class GameSfx
{
    const int SampleRate = 44100;

    static AudioSource _source;
    static AudioClip[] _zombieHitNormal;
    static AudioClip[] _zombieHitHeadshot;
    static AudioClip _playerHurt;
    static AudioClip _reloadMagOut, _reloadMagIn, _reloadRack;
    static AudioClip[] _lightning;
    static AudioClip _explosion, _shockwave, _laser, _heal;

    // 同一帧多次触发时按 √次数 衰减音量，避免成群受击叠成一团爆音
    static int _lastPlayFrame = -1;
    static int _playsThisFrame;

    static void Ensure()
    {
        if (_source != null) return;

        var go = new GameObject("GameSfx");
        if (Application.isPlaying) Object.DontDestroyOnLoad(go);
        _source = go.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 0f;          // 2D
        _source.loop = false;
        _source.ignoreListenerPause = true;
        _source.volume = 1f;

        _zombieHitNormal = new AudioClip[3];
        for (int i = 0; i < _zombieHitNormal.Length; i++)
            _zombieHitNormal[i] = MakeZombieHit(i, false);
        _zombieHitHeadshot = new AudioClip[2];
        for (int i = 0; i < _zombieHitHeadshot.Length; i++)
            _zombieHitHeadshot[i] = MakeZombieHit(i + 10, true);
        _playerHurt = MakePlayerHurt();
    }

    /// <summary>僵尸被击中：短促的闷响"噗/砰"，爆头更清脆、更响。</summary>
    public static void PlayZombieHit(bool headshot)
    {
        Ensure();
        var pool = headshot ? _zombieHitHeadshot : _zombieHitNormal;
        var clip = pool[UnityEngine.Random.Range(0, pool.Length)];
        Play(clip, headshot ? 0.62f : 0.5f);
    }

    /// <summary>玩家被打：低沉的"咚"重击 + 短促噪声刺感，比僵尸受击更沉、更突出。</summary>
    public static void PlayPlayerHurt()
    {
        Ensure();
        Play(_playerHurt, 0.9f);
    }

    /// <summary>换弹：旧弹匣脱出（短促下滑+轻金属响）。</summary>
    public static void PlayReloadMagOut()
    {
        Ensure();
        if (_reloadMagOut == null) _reloadMagOut = MakeClick("sfx_reload_magout", 0.13f, 520f, 180f, 0.55f, 0.35f, 15f);
        Play(_reloadMagOut, 0.55f);
    }

    /// <summary>换弹：新弹匣推到位（更脆的"咔哒"）。</summary>
    public static void PlayReloadMagIn()
    {
        Ensure();
        if (_reloadMagIn == null) _reloadMagIn = MakeClick("sfx_reload_magin", 0.16f, 760f, 230f, 0.65f, 0.55f, 19f);
        Play(_reloadMagIn, 0.62f);
    }

    /// <summary>换弹：拉栓上膛（两段式"咔嚓"）。</summary>
    public static void PlayReloadRack()
    {
        Ensure();
        if (_reloadRack == null) _reloadRack = MakeRack();
        Play(_reloadRack, 0.62f);
    }

    /// <summary>放电电弧：噼啪爆裂 + 高频电流刺感 + 低频嗡鸣。soft 用于连锁 / 命中（更轻）。</summary>
    public static void PlayLightning(bool soft = false)
    {
        Ensure();
        if (_lightning == null)
        {
            _lightning = new AudioClip[2];
            _lightning[0] = MakeLightning(0);
            _lightning[1] = MakeLightning(1);
        }
        Play(_lightning[soft ? 1 : 0], soft ? 0.5f : 0.62f);
    }

    /// <summary>
    /// 程序化电弧声：
    /// 白噪声差分得到高频"刺啦"→ 随机脉冲包络模拟噼啪断续；
    /// 叠低频下扫的电流嗡鸣与开头爆裂下扫，形成"放电"而不是普通噪声。
    /// </summary>
    static AudioClip MakeLightning(int seed)
    {
        bool soft = seed == 1;
        float dur = soft ? 0.24f : 0.34f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219 + seed * 7919);

        float prevNoise = 0f;
        float crackle = 0f;
        float crackleDecay = Mathf.Exp(-1f / (SampleRate * (soft ? 0.011f : 0.018f)));
        float humPhase = 0f, burstPhase = 0f;

        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float t = (float)i / n;

            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float high = noise - prevNoise * 0.86f;      // 高频分量（去直流、保留刺感）
            prevNoise = noise;

            // 随机重触发 + 指数衰减的包络：一连串噼啪
            if (rng.NextDouble() < (soft ? 0.0065 : 0.0105)) crackle = 1f;
            crackle *= crackleDecay;

            // 低频嗡鸣：电流底座，缓慢下扫
            float humF = Mathf.Lerp(soft ? 76f : 58f, soft ? 44f : 32f, k);
            humPhase += 2f * Mathf.PI * humF / SampleRate;
            float hum = Mathf.Sin(humPhase) * 0.6f + Mathf.Sin(humPhase * 2.31f) * 0.28f;

            // 开头爆裂：快速下扫正弦，短促衰减
            float burstF = Mathf.Lerp(soft ? 520f : 760f, soft ? 150f : 110f, Mathf.Pow(k, 0.55f));
            burstPhase += 2f * Mathf.PI * burstF / SampleRate;
            float burst = Mathf.Sin(burstPhase) * Mathf.Exp(-k * (soft ? 22f : 14f));

            float env = Mathf.Min(1f, k * 70f) * Mathf.Exp(-k * (soft ? 4.2f : 2.3f));
            float s = high * (0.30f + 0.70f * crackle) * (soft ? 0.62f : 0.9f)
                    + hum * 0.22f * (1f - k * 0.65f)
                    + burst * (soft ? 0.38f : 0.55f);
            data[i] = s * env;
        }
        Finish(data, 0.86f);
        return ToClip("sfx_lightning_" + seed, data);
    }

    /// <summary>休整回血：三连上行的柔和铃音（C5→E5→G5），安静舒缓。</summary>
    public static void PlayHeal()
    {
        Ensure();
        if (_heal == null) _heal = MakeHeal();
        Play(_heal, 0.52f);
    }

    static AudioClip MakeHeal()
    {
        const float dur = 0.62f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        float[] notes = { 523.25f, 659.25f, 783.99f };   // C5 / E5 / G5
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SampleRate;
            float k = (float)i / n;
            float tail = Mathf.Min(1f, k * 24f) * Mathf.Exp(-k * 2.6f);   // 尾部留一点余韵
            float s = 0f;
            for (int j = 0; j < notes.Length; j++)
            {
                float nt = t - j * 0.085f;
                if (nt <= 0f) continue;
                float a = Mathf.Exp(-nt * 6.8f) * Mathf.Min(1f, nt * 120f);
                float ph = 2f * Mathf.PI * notes[j] * nt;
                s += (Mathf.Sin(ph) + 0.22f * Mathf.Sin(ph * 2f)) * a * 0.34f;
            }
            data[i] = s * tail;
        }
        Finish(data, 0.72f);
        return ToClip("sfx_heal", data);
    }

    /// <summary>爆炸：低频轰鸣 + 闷噪声 + 开头脆响（爆裂弹 / 尸爆术）。</summary>
    public static void PlayExplosion()
    {
        Ensure();
        if (_explosion == null) _explosion = MakeExplosion();
        Play(_explosion, 0.82f);
    }

    /// <summary>震荡波：低沉下扫"轰" + 带通噪声气浪。</summary>
    public static void PlayShockwave()
    {
        Ensure();
        if (_shockwave == null) _shockwave = MakeShockwave();
        Play(_shockwave, 0.72f);
    }

    /// <summary>湮灭射线：高频下扫的能量射线"滋——"声。</summary>
    public static void PlayLaser()
    {
        Ensure();
        if (_laser == null) _laser = MakeLaser();
        Play(_laser, 0.62f);
    }

    static AudioClip MakeExplosion()
    {
        const float dur = 0.5f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219 + 401);
        float lp = 0f, phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float env = Mathf.Exp(-k * 5.5f) * Mathf.Min(1f, k * 120f);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (noise - lp) * 0.12f;                      // 低通，闷
            float f = Mathf.Lerp(170f, 38f, Mathf.Pow(k, 0.5f));
            phase += 2f * Mathf.PI * f / SampleRate;
            float body = Mathf.Sin(phase) * 0.85f + Mathf.Sin(phase * 0.5f) * 0.25f;
            float crack = noise * Mathf.Exp(-k * 26f) * 0.5f; // 开头脆响
            data[i] = (body * 0.8f + lp * 2.6f + crack) * env;
        }
        Finish(data, 0.92f);
        return ToClip("sfx_explosion", data);
    }

    static AudioClip MakeShockwave()
    {
        const float dur = 0.55f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219 + 503);
        float phase = 0f, low = 0f, high = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            low += (noise - low) * 0.06f;                    // 很闷的低频噪声
            high += (noise - high) * 0.45f;
            float band = high - low;                         // 带通气浪
            float f = Mathf.Lerp(95f, 45f, Mathf.Pow(k, 0.6f));
            phase += 2f * Mathf.PI * f / SampleRate;
            float env = Mathf.Min(1f, k * 45f) * Mathf.Exp(-k * 4.5f);
            float s = Mathf.Sin(phase) * 0.7f + Mathf.Sin(phase * 2f) * 0.2f + band * 1.6f;
            data[i] = s * env;
        }
        Finish(data, 0.92f);
        return ToClip("sfx_shockwave", data);
    }

    static AudioClip MakeLaser()
    {
        const float dur = 0.38f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219 + 607);
        float phase = 0f, phase2 = 0f, prev = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float f = Mathf.Lerp(1900f, 260f, Mathf.Pow(k, 0.55f));
            phase += 2f * Mathf.PI * f / SampleRate;
            phase2 += 2f * Mathf.PI * f * 1.503f / SampleRate;
            float tri = Mathf.PingPong(phase / Mathf.PI, 1f) * 2f - 1f;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            float hp = noise - prev;                         // 高频刺感
            prev = noise;
            float carrier = Mathf.Sin(phase) * 0.55f + Mathf.Sin(phase2) * 0.25f + tri * 0.18f;
            float env = Mathf.Min(1f, k * 90f) * Mathf.Exp(-k * 5f);
            float s = carrier * 0.8f + hp * 0.30f * Mathf.Exp(-k * 7f);
            data[i] = s * env;
        }
        Finish(data, 0.82f);
        return ToClip("sfx_laser", data);
    }

    static AudioClip MakeClick(string name, float dur, float f0, float f1,
                               float noiseGain, float lpCoeff, float decay)
    {
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219 + name.Length * 131);
        float phase = 0f, lowNoise = 0f;
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float env = Mathf.Exp(-k * decay) * (1f - k);
            float f = Mathf.Lerp(f0, f1, k * k);
            phase += 2f * Mathf.PI * f / SampleRate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowNoise += (noise - lowNoise) * lpCoeff;
            data[i] = (Mathf.Sin(phase) * 0.5f + lowNoise * noiseGain) * env;
        }
        Finish(data, 0.85f);
        return ToClip(name, data);
    }

    static AudioClip MakeRack()
    {
        const float dur = 0.24f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261219);
        float phase = 0f, lowNoise = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / SampleRate;
            float env1 = Mathf.Exp(-t * 38f);
            float t2 = Mathf.Max(0f, t - 0.085f);
            float env2 = t >= 0.085f ? Mathf.Exp(-t2 * 30f) : 0f;
            float env = env1 * 0.8f + env2;
            float f = t < 0.085f ? Mathf.Lerp(900f, 420f, t / 0.085f)
                                 : Mathf.Lerp(1200f, 520f, t2 / 0.12f);
            phase += 2f * Mathf.PI * f / SampleRate;
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowNoise += (noise - lowNoise) * 0.6f;
            data[i] = (Mathf.Sin(phase) * 0.4f + lowNoise * 0.75f) * env;
        }
        Finish(data, 0.85f);
        return ToClip("sfx_reload_rack", data);
    }

    static void Play(AudioClip clip, float volume)
    {
        int frame = Time.frameCount;
        if (frame != _lastPlayFrame)
        {
            _lastPlayFrame = frame;
            _playsThisFrame = 0;
        }
        _playsThisFrame++;
        _source.PlayOneShot(clip, volume / Mathf.Sqrt(_playsThisFrame));
    }

    // ---------- 波形合成 ----------

    /// <summary>
    /// 僵尸受击：指数衰减的低频"闷响体"（快速下扫）+ 一阶低通噪声击打头。
    /// 爆头版音高抬高约 2 倍、时长更短。
    /// </summary>
    static AudioClip MakeZombieHit(int seed, bool headshot)
    {
        var rng = new System.Random(seed * 7919 + 17);
        float dur = headshot ? 0.11f : 0.15f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];

        float f0 = (headshot ? 210f : 150f) * (0.9f + (float)rng.NextDouble() * 0.2f);
        float f1 = f0 * 0.42f;
        float phase = 0f;
        float lowNoise = 0f;
        float decay = headshot ? 15f : 11f;
        float lpCoeff = headshot ? 0.55f : 0.35f;
        float noiseGain = headshot ? 0.75f : 0.6f;

        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;                      // 0..1 进度
            float env = Mathf.Exp(-k * decay);
            // 音高快速下扫的"闷响体"
            float f = Mathf.Lerp(f0, f1, k * k);
            phase += 2f * Mathf.PI * f / SampleRate;
            float body = Mathf.Sin(phase);
            // 一阶低通把白噪声变闷，作击打头
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowNoise += (noise - lowNoise) * lpCoeff;
            float s = body * 0.55f + lowNoise * noiseGain;
            data[i] = s * env;
        }

        Finish(data, 0.85f);
        return ToClip("sfx_zombie_hit_" + (headshot ? "h" : "n") + seed, data);
    }

    /// <summary>
    /// 玩家受击：更低沉更长（约 0.34s）。
    /// 120→42Hz 快速下扫的正弦 + 二次谐波（存在感）+ 很闷的低频噪声 + 开头短促高频"啪"。
    /// </summary>
    static AudioClip MakePlayerHurt()
    {
        const float dur = 0.34f;
        int n = Mathf.CeilToInt(SampleRate * dur);
        var data = new float[n];
        var rng = new System.Random(20261215);

        float phase = 0f;
        float lowNoise = 0f;
        float hissNoise = 0f;

        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            float env = Mathf.Exp(-k * 5.5f);
            // 重击低频：快速下扫
            float f = Mathf.Lerp(120f, 42f, Mathf.Pow(k, 0.6f));
            phase += 2f * Mathf.PI * f / SampleRate;
            float body = Mathf.Sin(phase) * 0.85f + Mathf.Sin(phase * 2f) * 0.16f;

            float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
            lowNoise += (noise - lowNoise) * 0.10f;      // 很闷的低频噪声
            hissNoise += (noise - hissNoise) * 0.60f;    // 起头的高频"啪"
            float hiss = hissNoise * Mathf.Exp(-k * 34f);

            float s = body * 0.65f + lowNoise * 1.1f + hiss * 0.35f;
            data[i] = s * env;
        }

        Finish(data, 0.9f);
        return ToClip("sfx_player_hurt", data);
    }

    /// <summary>归一化到指定峰值 + 首尾淡入淡出防爆音。</summary>
    static void Finish(float[] data, float peak)
    {
        float max = 0f;
        for (int i = 0; i < data.Length; i++)
        {
            float a = Mathf.Abs(data[i]);
            if (a > max) max = a;
        }
        float scale = max > 1e-5f ? peak / max : 0f;
        for (int i = 0; i < data.Length; i++) data[i] *= scale;

        int fadeIn = Mathf.Min(SampleRate / 1000 * 2, data.Length);       // 2ms
        for (int i = 0; i < fadeIn; i++) data[i] *= (float)i / fadeIn;
        int fadeOut = Mathf.Min(SampleRate / 1000 * 6, data.Length);      // 6ms
        for (int i = 0; i < fadeOut; i++)
            data[data.Length - 1 - i] *= (float)i / fadeOut;
    }

    static AudioClip ToClip(string name, float[] data)
    {
        var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
