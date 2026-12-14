# Pads8: 8-player local play for Brawlhalla on PC

[العربية](#العربية)

> 🎮 **Made for Brawlhalla.** Pads8 is built and tested only for **Brawlhalla's 8-player local
> Couch Party** on PC (Steam). Other games aren't supported.

> 💡 **Want one app for all your games?** Download **[PadSwitch](https://github.com/blbl25522-design/PadSwitch/releases/latest)**.
> It fixes XInput limits in any game and has a **ready-made Brawlhalla profile** that does exactly
> what Pads8 does, so you don't need this tool. Pads8 is for Brawlhalla only; PadSwitch works with every game.

Brawlhalla's Couch Party supports 8 players, but on PC the 5th controller usually doesn't work.
Pads8 lets **8 real controllers** play local matches. It doesn't use keyboard emulation and it
doesn't touch the game.

![8 players in Couch Party](screenshots/lobby-8-players.png)

## Why the 5th controller fails

Brawlhalla runs on Adobe AIR. Testing AIR 51.1.1.4 showed three limits:

1. **XInput stops at 4.** Windows gives XInput (Xbox-style) controllers only 4 slots.
2. **One Xbox pad hides every other pad.** If any XInput pad is connected when the game starts,
   AIR ignores all DirectInput pads (PlayStation and generic pads).
3. **Identical pads mirror each other.** DirectInput pads with the same model ID (VID/PID) all
   return the first pad's input. That's why 8 PS4 controllers move as one.

## How Pads8 fixes it

- It reads your real controllers itself. Xbox pads are read through their HID device, so the
  XInput limit of 4 doesn't apply.
- It creates one **virtual PS4 controller per real controller**, each with its own model ID, so the
  game sees 8 separate pads.
- It hides your real controllers from the game with **HidHide** while Pads8 is running, and
  restores HidHide's settings when you press Stop.

The game's files, memory and process are never touched.

## Supported controllers

| Controller | Supported |
|---|---|
| Xbox One / Series (USB, Bluetooth, Xbox Wireless Adapter), Xbox 360 | ✅ no limit of 4 |
| PS4 DualShock 4 (USB, Bluetooth) | ✅ |
| PS5 DualSense / DualSense Edge (USB, Bluetooth) | ✅ |
| Generic DirectInput pads, Switch Pro | ❌ not yet |

Any mix works, up to 8 in total.

## Requirements

- Windows 10 or 11, 64-bit (.NET Framework 4 is built in)
- [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases) (creates the virtual controllers).
  The project is no longer developed, but the driver still works and many tools rely on it.
- [HidHide](https://github.com/nefarius/HidHide/releases) (hides the real controllers from the game)

Restart Windows after installing both.

## How to use

1. Download `Pads8.exe` from [Releases](../../releases). Windows may show a SmartScreen warning
   because the file isn't signed: click **More info → Run anyway**.
2. Close Brawlhalla, DS4Windows, reWASD and any other controller tool. If a controller acts strangely,
   turn off Steam Input for Brawlhalla.
3. Connect all controllers, open **Pads8.exe** and press **Start**.
4. Press a button on each controller: only **its own row** should turn green.
5. Start Brawlhalla, open **Offline Play → Couch Party**, press **△ / Y** for Settings and set
   **Max Players = 8**.
6. Each player presses **✕ / A** to join. All controllers show PlayStation button icons.
7. When you're done, close the game, then press **Stop** in Pads8 to restore your controllers.

> ⚠️ **Local play only.** Stop Pads8 before playing online. It doesn't touch the game or its
> anti-cheat, but I can't promise how the game's developers view controller tools.

## Notes

- Xbox pads report both triggers on one shared axis, so pressing LT and RT together cancels them out.
- The Xbox Guide button isn't mapped.
- The language and the light/dark theme follow Windows. Use the **AR / EN** and **☀ / ☾** buttons in the
  window to switch.

| Light | Dark |
|---|---|
| ![Pads8 light](screenshots/app-light.png) | ![Pads8 dark](screenshots/app-dark.png) |

## Troubleshooting

| Problem | Fix |
|---|---|
| "The ViGEmBus driver is not installed" | Install ViGEmBus, then restart Windows |
| "HidHide is not installed" | Install HidHide, then restart Windows |
| A player can't join | Check that each controller lights only its own row, and that Max Players is 8 |
| Controllers move together | Another controller tool is running. Close it, then press Stop and Start |
| Controllers still hidden after closing | Open Pads8 again: it restores HidHide on start |

For a bug report, run this in the Pads8 folder and attach `dump.txt`:

```powershell
.\Pads8.exe --dump dump.txt 5
```

## Building from source

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

This uses the C# compiler included in Windows, builds `Pads8.exe` and runs the mapping tests.
GitHub Actions builds every release from this source.

## Verification

- The 8-player screenshots were taken with 8 virtual PS4 controllers driven by a test script.
- Pads8 itself was tested with 6 real Xbox Series controllers on an Xbox Wireless Adapter.
- Built with help from AI (Claude).

## License

[MIT](LICENSE). Pads8 isn't affiliated with Blue Mammoth Games or Ubisoft. Brawlhalla is their trademark.

---

<div dir="rtl">

## العربية

> 🎮 **أداة خاصة بلعبة Brawlhalla.** صُممت Pads8 وجُرّبت فقط للعب **8 لاعبين محليًا في وضع Couch Party**
> في Brawlhalla على PC (Steam). الألعاب الأخرى غير مدعومة.

> 💡 **تريد تطبيقًا لكل ألعابك؟** حمّل **[PadSwitch](https://github.com/blbl25522-design/PadSwitch/releases/latest)**.
> يحل مشاكل XInput في كل الألعاب، وفيه **بروفايل جاهز للعبة Brawlhalla** يغنيك عن هذه الأداة.
> الوظيفة نفسها، لكن Pads8 خاصة بلعبة Brawlhalla فقط، أما PadSwitch فمخصص لكل الألعاب.

يدعم وضع Couch Party في Brawlhalla حتى 8 لاعبين، لكن اليد الخامسة لا تعمل غالبًا على PC.
تجعل Pads8 **8 أيدٍ حقيقية** تلعب محليًا، بدون محاكاة الكيبورد وبدون تعديل اللعبة.

### سبب المشكلة
1. نظام XInput في Windows لا يقبل إلا 4 أيدي Xbox.
2. إذا وُصلت يد Xbox واحدة، تتجاهل اللعبة كل أيدي سوني والأيدي العامة.
3. الأيدي المتطابقة في رقم الطراز تتحرك كأنها يد واحدة.

### الحل
- تقرأ الأداة أيديك الحقيقية بنفسها، وتقرأ أيدي Xbox عبر HID بلا حد 4.
- تنشئ لكل يد **يد PS4 وهمية برقم طراز مختلف**.
- تخفي أيديك الحقيقية عن اللعبة عبر **HidHide** أثناء التشغيل، وتعيد الإعدادات عند الإيقاف.

### الأيدي المدعومة
Xbox One / Series / 360 (بلا حد 4)، وسوني PS4، وسوني PS5. أي خليط حتى 8 أيدٍ.

### المتطلبات
Windows 10 أو 11 بنسخة 64-bit، مع [ViGEmBus](https://github.com/nefarius/ViGEmBus/releases)
و[HidHide](https://github.com/nefarius/HidHide/releases). أعد تشغيل Windows بعد تثبيتهما.

### طريقة الاستخدام
1. حمّل `Pads8.exe` من [Releases](../../releases). إذا ظهر تحذير SmartScreen فاضغط **More info** ثم **Run anyway**.
2. أغلق اللعبة وDS4Windows وreWASD وأي برنامج أيدٍ آخر.
3. وصّل الأيدي، وافتح Pads8، واضغط **تشغيل**.
4. اضغط زرًا في كل يد، ويجب أن يضيء **صفها وحده**.
5. افتح اللعبة ثم **Offline Play ← Couch Party**، واضغط **△ / Y** للإعدادات واجعل **Max Players = 8**.
6. يضغط كل لاعب **✕ / A** للانضمام.
7. بعد اللعب أغلق اللعبة، ثم اضغط **إيقاف** في الأداة.

> ⚠️ **للعب المحلي فقط.** أوقف الأداة قبل اللعب أونلاين.

تتبع لغة الأداة ووضعها الفاتح أو الداكن إعدادات Windows، وللتبديل استخدم الزرين **AR / EN** و**☀ / ☾** في النافذة.

</div>
