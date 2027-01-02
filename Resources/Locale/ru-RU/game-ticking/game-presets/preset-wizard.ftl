## Survivor

roles-antag-survivor-name = Выживший
# It's a Halo reference
roles-antag-survivor-objective = Текущая задача: Выжить

survivor-role-greeting =
    Вы — выживший.
    Ваша главная задача остаться в живых и вернуться на ЦК.
    Накопите столько огневой мощи, сколько необходимо для гарантии вашего выживания.
    Никому не доверяйте.

survivor-round-end-dead-count =
    { $deadCount ->
        [one] [color=red]{ $deadCount }[/color] выживший умер.
        *[other] [color=red]{ $deadCount }[/color] выживших умерло.
    }

survivor-round-end-alive-count =
    { $aliveCount ->
        [one] [color=yellow]{ $aliveCount }[/color] выживший остался на станции.
        *[other] [color=yellow]{ $aliveCount }[/color] выживших осталось на станции.
    }

survivor-round-end-alive-on-shuttle-count =
    { $aliveCount ->
        [one] [color=green]{ $aliveCount }[/color] выживший выбрался живым.
        *[other] [color=green]{ $aliveCount }[/color] выживших выбралось живыми.
    }

## Wizard
# Goob commented out.
#objective-issuer-swf = [color=turquoise]The Space Wizards Federation[/color]
#
#wizard-title = Wizard
#wizard-description = There's a Wizard on the station! You never know what they might do.
#
#roles-antag-wizard-name = Wizard
#roles-antag-wizard-objective = Teach them a lesson they'll never forget.
#
#wizard-role-greeting =
#    It's wizard time, fireball!
#    There's been tensions between the Space Wizards Federation and NanoTrasen. You've been selected by the Space Wizards Federation to pay a visit to the station and "remind them" why spellcasters are not to be trifled with.
#    Cause mayhem and destruction! What you do is up to you, but remember that the Space Wizards want you to make it out alive.
#
#wizard-round-end-name = wizard

## TODO: Wizard Apprentice (Coming sometime post-wizard release)
