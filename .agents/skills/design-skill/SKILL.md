---
name: design-skill
description: 根据中文对话设计、修改、检查不思议迷宫工坊的普通专属技能、叠层被动、联动连斩或耗能状态技能。适合配置触发、暴击、逐层限次、状态别名和特效。实现新游戏机制另用 custom-gumball。
---

# 工坊技能设计

按[设计与输出规范](references/design.md)整理需求。该文件编入桌面软件并用于模型请求。以 Workshop.Core 中的 Creation 和 StackSkill 为校验依据。范围外的机制先说明限制，不生成脚本，不能用文案代替真实效果。

对话接口返回规范中的整体响应。若用户明确要个人模板文件，只把响应中的 draft 保存为 UTF-8 JSON，用 Creation.FromJson 校验。图标由用户在工坊本地选择。未获授权不覆盖原稿、不写游戏文件、不上传作品。遵守仓库的 Git 和素材授权规范。
