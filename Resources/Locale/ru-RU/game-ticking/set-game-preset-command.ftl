# SPDX-FileCopyrightText: 2023 Nemanja <98561806+EmoGarbage404@users.noreply.github.com>
# SPDX-FileCopyrightText: 2024 Errant <35878406+Errant-4@users.noreply.github.com>
# SPDX-FileCopyrightText: 2024 metalgearsloth <31366439+metalgearsloth@users.noreply.github.com>
# SPDX-FileCopyrightText: 2025 Aiden <28298836+Aidenkrz@users.noreply.github.com>
# SPDX-FileCopyrightText: 2025 Aiden <aiden@djkraz.com>
#
# SPDX-License-Identifier: AGPL-3.0-or-later

set-game-preset-command-description = Установить игровой пресет для текущего раунда.
set-game-preset-command-help-text = setgamepreset <id> [количество раундов, по умолчанию 1]
set-game-preset-command-hint-1 = <id>
set-game-preset-command-hint-2 = [количество раундов]
set-game-preset-command-hint-3 = [пресет для обмана]

set-game-preset-optional-argument-not-integer = Если второй аргумент предоставлен, он должен быть числом.
set-game-preset-preset-error = Не удаётся найти игровой пресет "{ $preset }"
set-game-preset-decoy-error = Если третий аргумент предоставлен, он должен быть валидным пресетом. Не удаётся найти игровой пресет "{ $preset }"

#set-game-preset-preset-set = Set game preset to "{$preset}"
set-game-preset-preset-set-finite = Установлен пресет "{ $preset }" на { $rounds ->
    [one] следующий раунд
    [few] следующие { $rounds } раунда
    *[other] следующие { $rounds } раундов
}.
set-game-preset-preset-set-finite-with-decoy = Установлен пресет "{ $preset }" на { $rounds ->
    [one] следующий раунд
    [few] следующие { $rounds } раунда
    *[other] следующие { $rounds } раундов
}, отображая в лобби { $decoy }.
