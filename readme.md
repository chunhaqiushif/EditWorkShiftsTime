# 编辑工作班次时长（C#） / Edit Work Shift Duration (C#)

由 AI 辅助开发，个人负责编辑、审阅与调试，介意请勿使用。

目前的代码与内容已经按照官方插件系统（IBarotraumaPlugin）重新组织，不再依赖 Lua For Barotrauma，直接由游戏原生插件加载器载入编译好的 `.dll`。

## 须知

- Mod 中使用 `.dll` 是存在风险的，这一点在游戏界面中也会提醒。
- 外部审阅代码可以访问 GitHub：<https://github.com/chunhaqiushif/EditWorkShiftsTime>
- 游戏内审阅请在提示的位置展开 Mod 并点击反编译选项来查看代码。

## 功能

- 可设置 1 个工作班次的时间长度：常规 10~60 分钟，启用作弊时最短 1 分钟；时长会同步给服务器内所有玩家。
- 班次剩余时间显示在战役地图、原版世界步计数器与哨站管理界面。
- 哨站管理界面提供「下一工作班次」按钮：按原版规则推进整班（不足一班的零头舍去、最少一班）并重新加载关卡。
- 可选设置，均可在设置页修改并在同一页应用：
  - 哨站燃料按班次结算：回合内冻结己方哨站反应堆与乙醇发电机的连续消耗，反应堆燃料在回合结束时按班次一次性扣减。
  - 船员生成在潜艇内。
  - 研究进度按班次结算，替代原版按世界步结算。
  - 哨站管理快捷键：拥有哨站后，按绑定的按键（默认 F9）打开或关闭哨站管理界面；按键在设置页改绑，点“应用”后生效。
  - 哨站成员严格生成在哨站：默认关闭；开启后每回合开始把己方哨站居民放回哨站出生点并清除残留指令。
- 如果发现玩家之间工作时长不一致，可以手动同步，请输入指令：`syncworkshifts`
- 作弊指令（需先 `enablecheats`）：`ownthisoutpost` 接管当前停靠的哨站；`finishoutpostresearchnow` 立即完成当前研究。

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

- Set the duration of a work shift: 10~60 minutes normally, down to 1 minute with cheats enabled; the duration is synced to everyone on the server.
- The remaining shift time is shown on the campaign map, in the vanilla world step counter and in the outpost management UI.
- The outpost management UI has a "Next work shift" button: it advances whole shifts following vanilla rules (leftover time is discarded, at least one shift) and reloads the level.
- Optional settings, editable on the mod settings page and applied from that page:
  - Bill outpost fuel per work shift: freezes continuous fuel consumption of your outpost's reactor and ethanol generators during a round, and deducts reactor fuel once per shift when the round ends.
  - Spawn crew inside the submarine.
  - Settle research progress per work shift instead of per world step.
  - Outpost management hotkey: once you own an outpost, press the bound key (default F9) to open or close the outpost management UI; rebind it on the settings page and click Apply.
  - Keep outpost dwellers inside the outpost (off by default): at the start of each round, dwellers of your own outposts are moved back to outpost spawn points and their leftover orders are cleared.
- If you find that work shift durations are inconsistent among players, you can manually sync with the command: `syncworkshifts`
- Cheat commands (require `enablecheats` first): `ownthisoutpost` takes over the outpost you are docked at; `finishoutpostresearchnow` instantly finishes the current research.

**The mod is currently undergoing testing; please let me know if you encounter any issues.**
