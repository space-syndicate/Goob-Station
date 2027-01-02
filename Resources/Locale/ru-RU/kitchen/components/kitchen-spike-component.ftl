# SPDX-FileCopyrightText: 2021 DrSmugleaf <DrSmugleaf@users.noreply.github.com>
# SPDX-FileCopyrightText: 2021 FoLoKe <36813380+FoLoKe@users.noreply.github.com>
# SPDX-FileCopyrightText: 2021 Galactic Chimp <63882831+GalacticChimp@users.noreply.github.com>
# SPDX-FileCopyrightText: 2021 ShadowCommander <10494922+ShadowCommander@users.noreply.github.com>
# SPDX-FileCopyrightText: 2021 mirrorcult <notzombiedude@gmail.com>
# SPDX-FileCopyrightText: 2022 Leon Friedrich <60421075+ElectroJr@users.noreply.github.com>
# SPDX-FileCopyrightText: 2022 metalgearsloth <31366439+metalgearsloth@users.noreply.github.com>
# SPDX-FileCopyrightText: 2022 mirrorcult <lunarautomaton6@gmail.com>
# SPDX-FileCopyrightText: 2024 lzk <124214523+lzk228@users.noreply.github.com>
# SPDX-FileCopyrightText: 2024 yglop <95057024+yglop@users.noreply.github.com>
# SPDX-FileCopyrightText: 2025 Aiden <28298836+Aidenkrz@users.noreply.github.com>
# SPDX-FileCopyrightText: 2025 Aiden <aiden@djkraz.com>
#
# SPDX-License-Identifier: AGPL-3.0-or-later

comp-kitchen-spike-deny-collect = { CAPITALIZE($this) } уже чем-то занят, сначала закончите срезать мясо!
comp-kitchen-spike-deny-butcher = { CAPITALIZE($victim) } не может быть разделан на { $this }.
comp-kitchen-spike-deny-changeling = { CAPITALIZE($victim) } сопротивляется своей участи { $this }.
comp-kitchen-spike-deny-absorbed = { CAPITALIZE($victim) } не осталось ничего для разделки.
comp-kitchen-spike-deny-butcher-knife = { CAPITALIZE($victim) } не может быть разделан на { $this }, используйте нож для разделки.
comp-kitchen-spike-deny-not-dead = { CAPITALIZE($victim) } не может быть разделан. { CAPITALIZE(SUBJECT($victim)) } { GENDER($victim) ->
    [male] ещё жив
    [female] ещё жива
    [epicene] ещё живы
    *[neuter] ещё живо
}!
comp-kitchen-spike-begin-hook-self = Вы начинаете насаживать себя на { $this }!
comp-kitchen-spike-begin-hook-self-other = { CAPITALIZE($victim) } начинает насаживать { REFLEXIVE($victim) } себя на { $hook }!

comp-kitchen-spike-begin-hook-other-self = Вы начинаете насаживать себя { CAPITALIZE($victim) } на { $hook }!
comp-kitchen-spike-begin-hook-other = { CAPITALIZE($user) } начинает насаживать { CAPITALIZE($victim) } на { $hook }!

comp-kitchen-spike-hook-self = Вы бросаетесь на { $hook }!
comp-kitchen-spike-hook-self-other = { CAPITALIZE($victim) } бросается на { $hook }!

comp-kitchen-spike-hook-other-self = Вы повесили { CAPITALIZE($victim) } на { $hook }!
comp-kitchen-spike-hook-other = { CAPITALIZE($user) } { GENDER($user) ->
    [male] повесил
    [female] повесила
    [epicene] повесили
    *[neuter] повесило
} { CAPITALIZE($victim) } на { $hook }!

comp-kitchen-spike-begin-unhook-self = Вы начинаете слезать с { $hook }!
comp-kitchen-spike-begin-unhook-self-other = { CAPITALIZE($victim) } начинает слезать с { $hook }!

comp-kitchen-spike-begin-unhook-other-self = Вы начинаете снимать { CAPITALIZE($victim) } с { $hook }!
comp-kitchen-spike-begin-unhook-other = { CAPITALIZE($user) } начинает снимать { CAPITALIZE($victim) } с { $hook }!

comp-kitchen-spike-unhook-self = Вы слезли с { $hook }!
comp-kitchen-spike-unhook-self-other = { CAPITALIZE($victim) } слез с { $hook }!

comp-kitchen-spike-unhook-other-self = Вы сняли { CAPITALIZE($victim) } с { $hook }!
comp-kitchen-spike-unhook-other = { CAPITALIZE($user) } { GENDER($user) ->
    [male] снял
    [female] сняла
    [epicene] сняли
    *[neuter] сняло
} { CAPITALIZE($victim) } с { $hook }!

comp-kitchen-spike-begin-butcher-self = Вы начинаете разделывать { $victim }!
comp-kitchen-spike-begin-butcher = { CAPITALIZE($user) } начинает разделывать { $victim }!

comp-kitchen-spike-butcher-self = Вы разделали { $victim }!
comp-kitchen-spike-butcher = { CAPITALIZE($user) } { GENDER($user) ->
    [male] разделал
    [female] разделала
    [epicene] разделали
    *[neuter] разделало
} { $victim }!

comp-kitchen-spike-unhook-verb = Снять с крюка

comp-kitchen-spike-hooked = [color=red]На крюке { CAPITALIZE($victim) }![/color]

comp-kitchen-spike-meat-name = мясо { $victim }

comp-kitchen-spike-victim-examine = [color=orange]{ CAPITALIZE(SUBJECT($target)) } { CONJUGATE-BASIC($target, "выглядят", "выглядит") } довольно { GENDER($target) ->
    [male] худым
    [female] худой
    [epicene] худыми
    *[neuter] худым
}.[/color]
