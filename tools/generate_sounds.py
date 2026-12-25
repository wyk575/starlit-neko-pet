import asyncio
import json
import math
import os
import struct
import subprocess
import tempfile
import wave

OUT_DIR = os.path.normpath(
    os.path.join(
        os.path.dirname(os.path.abspath(__file__)),
        "..",
        "src",
        "StarlitNekoPet",
        "Assets",
        "Sounds",
    )
)
SAMPLE_RATE = 44100


def write_stereo_wav(path: str, samples_l: list[float], samples_r: list[float]) -> None:
    peak = max(
        max((abs(x) for x in samples_l), default=0.0),
        max((abs(x) for x in samples_r), default=0.0),
        1e-6,
    )
    target = 0.63  # approx -4 dB
    gain = min(target / peak, 2.0)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SAMPLE_RATE)
        frames = bytearray()
        for l_val, r_val in zip(samples_l, samples_r):
            li = max(-32767, min(32767, int(l_val * gain * 32767)))
            ri = max(-32767, min(32767, int(r_val * gain * 32767)))
            frames += struct.pack("<hh", li, ri)
        wf.writeframes(bytes(frames))


def add_bell_note(
    buf_l: list[float],
    buf_r: list[float],
    start_sec: float,
    freq: float,
    dur_sec: float,
    amp: float = 0.5,
    pan: float = 0.0,
) -> None:
    start_i = int(start_sec * SAMPLE_RATE)
    n = int(dur_sec * SAMPLE_RATE)
    left_g = amp * math.sqrt((1.0 - pan) * 0.5) * 1.2
    right_g = amp * math.sqrt((1.0 + pan) * 0.5) * 1.2
    delay_r = int(0.008 * SAMPLE_RATE)

    for i in range(n):
        idx = start_i + i
        if idx >= len(buf_l):
            break
        t = i / SAMPLE_RATE
        attack = 1.0 - math.exp(-t * 220.0)
        decay1 = math.exp(-t * 4.8)
        decay2 = math.exp(-t * 9.5)
        decay3 = math.exp(-t * 14.0)
        sig = (
            math.sin(2.0 * math.pi * freq * t) * decay1 * 0.72
            + math.sin(2.0 * math.pi * freq * 2.0 * t) * decay2 * 0.20
            + math.sin(2.0 * math.pi * freq * 3.0 * t) * decay3 * 0.08
        ) * attack
        buf_l[idx] += sig * left_g
        r_idx = idx + delay_r
        if r_idx < len(buf_r):
            buf_r[r_idx] += sig * right_g


def make_chimes() -> None:
    os.makedirs(OUT_DIR, exist_ok=True)

    # 1. chime_pet.wav: crisp two-note sparkle ding-dong (C6 -> G6)
    n = int(0.60 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 1046.50, 0.50, 0.65, -0.22)
    add_bell_note(l, r, 0.09, 1567.98, 0.48, 0.55, 0.22)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_pet.wav"), l, r)

    # 2. chime_shy.wav: playful tiny harp trio (E6 -> F#6 -> B6)
    n = int(0.70 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 1318.51, 0.48, 0.55, -0.3)
    add_bell_note(l, r, 0.08, 1479.98, 0.48, 0.52, 0.0)
    add_bell_note(l, r, 0.16, 1975.53, 0.52, 0.50, 0.3)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_shy.wav"), l, r)

    # 3. chime_sweet.wav: dreamy starlit 4-note arpeggio (C6 -> E6 -> G6 -> B6)
    n = int(0.95 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    for st, f, pan in [(0.00, 1046.50, -0.35), (0.08, 1318.51, -0.12), (0.16, 1567.98, 0.12), (0.24, 1975.53, 0.35)]:
        add_bell_note(l, r, st, f, 0.65, 0.48, pan)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_sweet.wav"), l, r)

    # 4. chime_sleep.wav: gentle descending music box lullaby (G5 -> E5 -> C5)
    n = int(1.00 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 783.99, 0.68, 0.52, 0.25)
    add_bell_note(l, r, 0.16, 659.25, 0.68, 0.48, 0.0)
    add_bell_note(l, r, 0.32, 523.25, 0.65, 0.45, -0.25)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_sleep.wav"), l, r)

    # 5. chime_wake.wav: bright ascending wake chime (C5 -> E5 -> G5 -> C6)
    n = int(0.80 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    for st, f, pan in [(0.00, 523.25, -0.3), (0.07, 659.25, -0.1), (0.14, 783.99, 0.1), (0.21, 1046.50, 0.3)]:
        add_bell_note(l, r, st, f, 0.55, 0.52, pan)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_wake.wav"), l, r)

    # 6. chime_drag.wav: cute rising bubble glide (480Hz -> 1120Hz) + tiny pop chime
    n = int(0.38 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    glide_n = int(0.22 * SAMPLE_RATE)
    phase = 0.0
    for i in range(glide_n):
        t = i / glide_n
        freq = 480.0 + (1120.0 - 480.0) * (t * t)
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = math.sin(t * math.pi) ** 0.7
        sig = math.sin(phase) * env * 0.65
        l[i] += sig
        r[i] += sig
    add_bell_note(l, r, 0.16, 1396.91, 0.21, 0.42, 0.1)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_drag.wav"), l, r)

    # 7. chime_eat.wav: bouncy joyful trio (D6 -> F#6 -> A6)
    n = int(0.68 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 1174.66, 0.42, 0.58, -0.25)
    add_bell_note(l, r, 0.08, 1479.98, 0.44, 0.55, 0.0)
    add_bell_note(l, r, 0.16, 1760.00, 0.50, 0.58, 0.25)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_eat.wav"), l, r)

    # 8. chime_wink.wav: sparkling bling star high twin chime (G6 -> D7)
    n = int(0.58 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 1567.98, 0.42, 0.52, -0.2)
    add_bell_note(l, r, 0.07, 2349.32, 0.48, 0.48, 0.2)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_wink.wav"), l, r)

    # 9. chime_combo.wav: dazzling 5-note rainbow starlight cascade (C6 -> E6 -> G6 -> B6 -> C7)
    n = int(1.15 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    for st, f, pan in [
        (0.00, 1046.50, -0.45),
        (0.06, 1318.51, -0.22),
        (0.12, 1567.98, 0.0),
        (0.18, 1975.53, 0.22),
        (0.24, 2093.00, 0.45),
    ]:
        add_bell_note(l, r, st, f, 0.78, 0.50, pan)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_combo.wav"), l, r)

    # 10. chime_peek.wav: playful sneaky peek up two-note ding (A5 -> E6)
    n = int(0.48 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    add_bell_note(l, r, 0.00, 880.00, 0.34, 0.55, -0.2)
    add_bell_note(l, r, 0.075, 1318.51, 0.38, 0.52, 0.2)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_peek.wav"), l, r)

    # 11. chime_trip.wav: cute comical slip-and-boop (glide 780Hz -> 240Hz + tiny soft bounce)
    n = int(0.55 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    slip_n = int(0.24 * SAMPLE_RATE)
    phase = 0.0
    for i in range(slip_n):
        t = i / slip_n
        freq = 780.0 - (780.0 - 240.0) * (t ** 0.75)
        phase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = math.sin(t * math.pi) ** 0.55
        sig = math.sin(phase) * env * 0.62
        l[i] += sig
        r[i] += sig
    boop_start = int(0.21 * SAMPLE_RATE)
    boop_n = int(0.18 * SAMPLE_RATE)
    bphase = 0.0
    for i in range(boop_n):
        idx = boop_start + i
        if idx >= n:
            break
        t = i / boop_n
        freq = 210.0 + 130.0 * math.sin(t * math.pi)
        bphase += 2.0 * math.pi * freq / SAMPLE_RATE
        env = math.exp(-t * 5.2) * (1.0 - math.exp(-t * 45.0))
        sig = math.sin(bphase) * env * 0.58
        l[idx] += sig
        r[idx] += sig
    add_bell_note(l, r, 0.32, 987.77, 0.22, 0.28, -0.18)
    add_bell_note(l, r, 0.38, 1174.66, 0.16, 0.25, 0.18)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_trip.wav"), l, r)

    # 12. chime_levelup.wav: dazzling 6-note galaxy arpeggio chord (C6 -> E6 -> G6 -> B6 -> D7 -> C7)
    n = int(1.45 * SAMPLE_RATE)
    l, r = [0.0] * n, [0.0] * n
    for st, f, amp, pan in [
        (0.00, 1046.50, 0.42, -0.48),
        (0.07, 1318.51, 0.44, -0.28),
        (0.14, 1567.98, 0.48, -0.08),
        (0.21, 1975.53, 0.50, 0.12),
        (0.28, 2349.32, 0.54, 0.32),
        (0.36, 2093.00, 0.62, 0.00),
    ]:
        add_bell_note(l, r, st, f, 0.95, amp, pan)
    write_stereo_wav(os.path.join(OUT_DIR, "chime_levelup.wav"), l, r)

    print("Generated 12 chime WAVs.")


VOICE_LINES = [
    # pet (6)
    ("voice_pet_1.wav", "喵呜～", "+18Hz", "-2%"),
    ("voice_pet_2.wav", "呼噜呼噜～好舒服呀～", "+18Hz", "-4%"),
    ("voice_pet_3.wav", "嘻嘻，再摸一下嘛～", "+20Hz", "-2%"),
    ("voice_pet_4.wav", "喵～最喜欢你啦！", "+20Hz", "+0%"),
    ("voice_pet_5.wav", "耳朵都要被你摸软啦，再来一下下～", "+20Hz", "-2%"),
    ("voice_pet_6.wav", "嘿嘿，你的手好暖呀，本猫猫很满意哦！", "+18Hz", "-2%"),
    # shy (4)
    ("voice_shy_1.wav", "呀！摸头犯规啦～", "+22Hz", "+2%"),
    ("voice_shy_2.wav", "哼，才不是因为开心呢～", "+20Hz", "-2%"),
    ("voice_shy_3.wav", "喂、别一直盯着人家看啦，尾巴都要卷起来了！", "+22Hz", "+2%"),
    ("voice_shy_4.wav", "呜……这么温柔的话，人家会当真的喵～", "+18Hz", "-6%"),
    # sweet (5)
    ("voice_sweet_1.wav", "mua～给你一个星光蹭蹭！", "+19Hz", "-2%"),
    ("voice_sweet_2.wav", "今天也在角落陪着你哦～", "+16Hz", "-5%"),
    ("voice_sweet_3.wav", "不管开多少窗口，本猫猫的第一置顶永远是你！", "+18Hz", "-2%"),
    ("voice_sweet_4.wav", "偷偷告诉你，你认真的样子比银河还好看呢～", "+17Hz", "-4%"),
    ("voice_sweet_5.wav", "把今天攒下来的所有好运，都分给你一半好不好？", "+19Hz", "-3%"),
    # wink (3)
    ("voice_wink_1.wav", "啾咪～接好本猫猫的星光飞吻哦！", "+20Hz", "-2%"),
    ("voice_wink_2.wav", "比心心！今天也要超开心呀～", "+22Hz", "+0%"),
    ("voice_wink_3.wav", "叮咚！送你一颗满格爱心，不许退货哦！", "+20Hz", "+0%"),
    # eat (3)
    ("voice_eat_1.wav", "啊呜～小鱼干好好吃呀，谢谢你！", "+20Hz", "-2%"),
    ("voice_eat_2.wav", "咔哧咔哧……星光味的小鱼干最棒啦！", "+21Hz", "-1%"),
    ("voice_eat_3.wav", "嚼嚼嚼……被你投喂的感觉超级幸福喵！", "+19Hz", "-3%"),
    # curious (2)
    ("voice_curious_1.wav", "嗯？你在看什么呀，也带猫猫一起看嘛～", "+20Hz", "-2%"),
    ("voice_curious_2.wav", "歪头～是不是悄悄在想我呀？", "+21Hz", "-2%"),
    # wave (2)
    ("voice_wave_1.wav", "嗨嗨！星夜猫猫元气满格上线啦！", "+22Hz", "+2%"),
    ("voice_wave_2.wav", "哈喽呀～今天也要一起加油哦！", "+20Hz", "+0%"),
    # peek (2)
    ("voice_peek_1.wav", "被发现啦～其实一直在屏幕边偷偷看你呢！", "+21Hz", "-2%"),
    ("voice_peek_2.wav", "喵呜！靠这么近，是要把猫猫抱出来吗？", "+20Hz", "-2%"),
    # combo (2)
    ("voice_combo_1.wav", "哇啊啊！连摸五下大暴击，猫猫彻底沦陷啦，最爱你了喵！", "+22Hz", "+2%"),
    ("voice_combo_2.wav", "呼噜呼噜全功率发动！给你下场彩虹星星雨～", "+21Hz", "+2%"),
    # stretch (1)
    ("voice_stretch_1.wav", "唔嗯……伸个大懒腰，好舒服喵～", "+16Hz", "-6%"),
    # sleep / wake (2)
    ("voice_sleep_1.wav", "唔……晚安喵……", "+10Hz", "-14%"),
    ("voice_wake_1.wav", "唔喵？我醒啦～", "+16Hz", "-6%"),
    # drag (2)
    ("voice_drag_1.wav", "喵哇！突然被拎起来啦！", "+24Hz", "+6%"),
    ("voice_drag_2.wav", "呜哇！轻一点放我下来嘛，发卡要歪啦！", "+23Hz", "+4%"),
    # trip (4)
    ("voice_trip_1.wav", "哎呀扑通！摔了一跤……哼，猫猫才不疼呢，马上爬起来继续冲！", "+22Hz", "+2%"),
    ("voice_trip_2.wav", "呜哇绊到小脚丫啦！拍拍灰，本猫猫绝不气馁喵！", "+21Hz", "+2%"),
    ("voice_trip_3.wav", "唔……差点摔成猫饼！站起来再冲一次，小星星别想跑！", "+20Hz", "+0%"),
    ("voice_trip_4.wav", "痛痛飞走啦！这点小摔跤可拦不住星夜小猎手哦！", "+21Hz", "+1%"),
    # star launch & catch (5)
    ("voice_starlaunch_1.wav", "哇！小星星飞出去啦，看猫猫去把它扑回来！", "+23Hz", "+4%"),
    ("voice_starlaunch_2.wav", "冲鸭！闪闪发光的小星星，本猫猫来抓你咯！", "+22Hz", "+4%"),
    ("voice_starcatch_1.wav", "哒哒哒！抓到小星星啦，快摸摸头夸夸本猫猫嘛～", "+21Hz", "+1%"),
    ("voice_starcatch_2.wav", "哼哼，闪闪发光的小星星已经叼回来献给你咯！", "+20Hz", "+0%"),
    ("voice_starcatch_3.wav", "飞扑命中！不愧是本猫猫，连流星都能稳稳接住喵！", "+21Hz", "+2%"),
    # dance (3)
    ("voice_dance_1.wav", "转个圈圈跳支星光舞，今天也要超级开心喵！", "+21Hz", "+1%"),
    ("voice_dance_2.wav", "啦啦啦～看本猫猫的独家星夜圆舞曲！", "+22Hz", "+2%"),
    ("voice_dance_3.wav", "裙摆转起来啦！有没有被可爱的猫猫迷住呀？", "+20Hz", "+0%"),
    # pout (4)
    ("voice_pout_1.wav", "哼！不理猫猫的话，我就要鼓起腮帮子生气咯！", "+21Hz", "+2%"),
    ("voice_pout_2.wav", "喂、不许只顾着看屏幕不看我嘛，猫猫也是要哄的！", "+20Hz", "+1%"),
    ("voice_pout_3.wav", "哼哼……除非再摸两下头，不然本猫猫就不原谅你！", "+19Hz", "+0%"),
    ("voice_pout_4.wav", "才、才没有吃醋呢！只是觉得你应该多陪猫猫玩一会儿！", "+21Hz", "+1%"),
    # break reminder (3)
    ("voice_break_1.wav", "已经专注好久啦～快喝一口温水、活动一下脖子和肩膀吧！", "+18Hz", "-2%"),
    ("voice_break_2.wav", "猫猫提醒时间到！起身伸个懒腰，眼睛看看远处休息一会儿喵～", "+19Hz", "-2%"),
    ("voice_break_3.wav", "再厉害也要记得补水呀，喝完水回来猫猫给你鼓掌！", "+19Hz", "-1%"),
    # night reminder (3)
    ("voice_night_1.wav", "夜深啦……小星星都打哈欠了，快保存好东西去睡觉吧。", "+14Hz", "-8%"),
    ("voice_night_2.wav", "再熬夜的话猫猫要钻进被窝拉你一起睡咯，晚安好梦喵～", "+15Hz", "-6%"),
    ("voice_night_3.wav", "已经很晚啦，明天再继续也好呀，先把眼睛闭上休息吧。", "+14Hz", "-8%"),
    # dizzy / rapid-click warning (3)
    ("voice_dizzy_1.wav", "喂喂喂！点太快猫猫要转晕啦，歇两秒再摸嘛！", "+24Hz", "+5%"),
    ("voice_dizzy_2.wav", "停停停！手指快出残影啦，猫耳都要被你点冒烟了喵！", "+23Hz", "+5%"),
    ("voice_dizzy_3.wav", "呜哇别连点啦！给本猫猫两秒钟缓一缓嘛！", "+22Hz", "+4%"),
]


async def make_voices() -> None:
    import edge_tts

    voice = "zh-CN-XiaoyiNeural"
    os.makedirs(OUT_DIR, exist_ok=True)
    captions: dict[str, str] = {}

    with tempfile.TemporaryDirectory() as tmpdir:
        for fname, text, pitch, rate in VOICE_LINES:
            key = os.path.splitext(fname)[0]
            captions[key] = text
            wav_path = os.path.join(OUT_DIR, fname)
            if os.path.exists(wav_path) and os.path.getsize(wav_path) > 8192:
                print(f"Skipped existing {fname} ({os.path.getsize(wav_path) / 1024:.1f} KB)")
                continue

            mp3_path = os.path.join(tmpdir, fname.replace(".wav", ".mp3"))
            comm = edge_tts.Communicate(text, voice=voice, pitch=pitch, rate=rate)
            await comm.save(mp3_path)
            af = (
                "silenceremove=start_periods=1:start_threshold=-45dB:detection=peak,"
                "areverse,silenceremove=start_periods=1:start_threshold=-45dB:detection=peak,areverse,"
                "highpass=f=120,loudnorm=I=-16:TP=-2:LRA=9"
            )
            subprocess.run(
                [
                    "ffmpeg", "-y", "-i", mp3_path,
                    "-af", af,
                    "-map_metadata", "-1", "-fflags", "+bitexact",
                    "-ar", "44100", "-ac", "1", "-c:a", "pcm_s16le",
                    wav_path,
                ],
                check=True,
                stdout=subprocess.DEVNULL,
                stderr=subprocess.DEVNULL,
            )
            print(f"Generated {fname} ({os.path.getsize(wav_path) / 1024:.1f} KB)")

    captions_path = os.path.join(OUT_DIR, "voice_captions.json")
    with open(captions_path, "w", encoding="utf-8") as f:
        json.dump(captions, f, ensure_ascii=False, indent=2)
    print(f"Saved {len(captions)} captions -> {captions_path}")


if __name__ == "__main__":
    import sys
    mode = sys.argv[1] if len(sys.argv) > 1 else "all"
    if mode in ("all", "chimes"):
        make_chimes()
    if mode in ("all", "voices"):
        asyncio.run(make_voices())
