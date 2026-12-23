---
name: design-skill
description: 根据中文对话设计、修改和检查不思议迷宫工坊的单选效果卡、叠层被动、联动连斩或耗能技能。适合配置多项重复效果、条件、招式和特效，核对 v4 方案与 v1–v3、v5 技能作品。实现新游戏机制另用 custom-gumball。
---

# 工坊技能设计

1. 按[效果卡设计规范](references/cards.md)整理需求。桌面程序将该规范与 `SkillCatalog.AiGuide` 合成提示。查[单选目录](../../../src/Workshop.Core/SkillCatalog.json)和 `SkillCatalog.Default` 的示例，每个下拉只选一项。同类效果可重复追加，保留顺序、数量和引用关系。49 类效果各有支持的参数组合，候选项之间有联动限制。
2. 返回 `message` 和完整 v4 `plan`。可由[原版作品格式](references/design.md)完整表达的普通专属、叠层、耗能或连斩也可返回 `message` 和 v1–v3 `draft`。只回答问题时使用 `plan: null`。不要让模型直接产出 v5 作品、图标、脚本或外部界面。
3. 用 `CardDesign.Read` 校验完整响应。需要独立文件时，将其中的 `plan` 或 `draft` 对象单独保存为 UTF-8 JSON，分别用 `SkillPlan.FromJson` 或 `Creation.FromJson` 校验。原作品可用 `SkillPlan.FromCreation` 展开为卡片。核对预览和本地素材后才替换表单。
4. 用 `SkillPlan.ToCreation` 检查能否生成技能。兼容的配置优先沿用 v1–v3，其他组合通过 `ValidateForGame` 后生成内含 v4 方案的 v5 作品。v1 的 1–4 个互异效果键限制只用于旧格式。无法转换时保留完整 v4 方案并指出具体卡片或缺少的依赖，不删减效果、不用文案代替结算。

[装备与挂载](../../../specification/creations.md)还要检查图标要求、引用对象、游戏构建和挂载预览。离线校验只覆盖实际检查过的配置或模拟事件，游戏内效果须按 [validate-game](../validate-game/SKILL.md) 单独验证。未获授权不覆盖原稿、不写游戏文件、不上传作品。遵守仓库的 Git 和素材授权规范。
