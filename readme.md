# 编辑工作班次时长（C#） / Edit Work Shift Duration (C#)

由 AI 辅助开发，个人负责编辑、审阅与调试，介意请勿使用。

目前的代码与内容已经按照官方插件系统（IBarotraumaPlugin）重新组织，不再依赖 Lua For Barotrauma，直接由游戏原生插件加载器载入编译好的 `.dll`。

## 须知

- Mod 中使用 `.dll` 是存在风险的，这一点在游戏界面中也会提醒。
- 外部审阅代码可以访问 GitHub：<https://github.com/chunhaqiushif/EditWorkShiftsTime>
- 游戏内审阅请在提示的位置展开 Mod 并点击反编译选项来查看代码。

## 功能

- 可以设置 1 个工作班次的时间长度（10~60 mins），并同步给服务器的所有人。
- 如果发现玩家之间工作时长不一致，可以手动同步，请输入指令：`syncworkshifts`

**Mod 当前正在进行测试，如果有任何问题请告诉我。**

---

## About

Developed with AI assistance; editing, review and debugging are handled by me. Please do not use this mod if that bothers you.

The code and content have been reorganized around the official plugin system (`IBarotraumaPlugin`). It no longer depends on Lua For Barotrauma; the compiled `.dll` is loaded directly by the game's native plugin loader.

### Please note

- Using `.dll` files in a mod carries risks, and the game warns about this in its own UI.
- To review the code externally, visit GitHub: <https://github.com/chunhaqiushif/EditWorkShiftsTime>
- To review it in-game, expand the mod at the prompt and click the decompile option to view the code.

### Features

- You can set the duration of a work shift (10~60 mins) and sync it to everyone on the server.
- If you find that work durations are inconsistent among players, you can manually sync. Please enter the command: `syncworkshifts`

**The mod is currently undergoing testing; please let me know if you encounter any issues.**
