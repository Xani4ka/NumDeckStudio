<div align="center">

<img src="docs/images/logo.png" width="96" alt="Логотип NumDeck Studio">

# NumDeck Studio

**Перетвори дешевий USB NumPad на макропанель для Windows.**

<a href="https://github.com/Xani4ka/NumDeckStudio/releases/latest"><img src="https://img.shields.io/github/v/release/Xani4ka/NumDeckStudio?style=for-the-badge&logo=github&color=4C9AFF" alt="Випуск"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/releases"><img src="https://img.shields.io/github/downloads/Xani4ka/NumDeckStudio/total?style=for-the-badge&logo=icloud&logoColor=white&color=71DCCB" alt="Завантаження"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/stargazers"><img src="https://img.shields.io/github/stars/Xani4ka/NumDeckStudio?style=for-the-badge&logo=starship&logoColor=white&color=F1BD7B" alt="Зірки"></a>

<a href="https://github.com/Xani4ka/NumDeckStudio/commits/main"><img src="https://img.shields.io/github/last-commit/Xani4ka/NumDeckStudio?logo=git&logoColor=white" alt="Останній коміт"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/graphs/commit-activity"><img src="https://img.shields.io/github/commit-activity/m/Xani4ka/NumDeckStudio" alt="Активність"></a>
<a href="https://github.com/Xani4ka/NumDeckStudio/issues"><img src="https://img.shields.io/github/issues/Xani4ka/NumDeckStudio" alt="Відкриті issues"></a>
<img src="https://img.shields.io/github/repo-size/Xani4ka/NumDeckStudio" alt="Розмір репозиторію">
<img src="https://img.shields.io/github/languages/top/Xani4ka/NumDeckStudio" alt="Основна мова">

<a href="https://skillicons.dev"><img src="https://skillicons.dev/icons?i=cs,dotnet,go,powershell,windows" height="40" alt="C#, .NET, Go, PowerShell, Windows"></a>

[Завантажити](https://github.com/Xani4ka/NumDeckStudio/releases/latest) · [Швидкий старт](#швидкий-старт) · [Інструкція (рос.)](docs/GUIDE.md) · [English](README.md)

<img src="docs/images/editor.png" width="760" alt="Редактор NumDeck: панель клавіш, властивості та список дій">

</div>

NumDeck запускає макроси з окремого USB NumPad. Основна клавіатура разом із її цифровим блоком працює як завжди.

## Можливості

|  | Що вміє |
|:---:|---|
| 🚀 | **Запуск:** програми, файли, папки й сайти |
| ⌨️ | **Введення:** сполучення клавіш, текст і медіа для активного вікна |
| 🧩 | **Сценарії:** кроки, затримки й умови на візуальному полі або за розкладом |
| 👆 | **Натискання й утримання:** дві різні дії на одній клавіші |
| 🗂️ | **Профілі:** окремі набори клавіш для роботи, ігор чи стриму |
| 💻 | **Скрипти:** PowerShell, CMD, Python і JavaScript із підтвердженням перед кожним запуском |
| 🔒 | **Тільки макроси:** NumPad не друкує цифри у Windows |
| 🌍 | **Мови:** українська, англійська та російська |

<div align="center">
<img src="docs/images/scenario.png" width="760" alt="Поле сценарію з трьома з'єднаними кроками">
</div>

## Швидкий старт

1. Завантаж `NumDeckSetup.exe` зі сторінки [Releases](https://github.com/Xani4ka/NumDeckStudio/releases/latest) і запусти.
2. У майстрі натисни `5` на основній клавіатурі, потім `5` на USB NumPad. Так NumDeck дізнається, який блок використовувати.
3. Вибери клавішу в редакторі, клацни дію та натисни цю клавішу на NumPad.

Якщо закрити вікно, NumDeck залишиться у треї. Щоб вийти, клацни правою кнопкою на його значку та вибери **Вийти**.

## Режими підключення

Режим змінюється в **Налаштування → Підключення NumPad**.

| Режим | Цифри потрапляють у Windows | Що потрібно |
|---|---|---|
| Звичайний режим | Так | Нічого додаткового |
| Без WSL | Ні | [usbipd-win](https://github.com/dorssel/usbipd-win) |
| Через WSL | Ні | usbipd-win і WSL 2 |

Якщо потрібні лише макроси, почни з режиму **Без WSL**: він швидше підключається та використовує менше пам'яті. Першого разу Windows може попросити права адміністратора.

## Питання

<details>
<summary><b>Які NumPad підтримуються?</b></summary>

NumDeck розробляється й перевіряється з GEMBIRD KPD-01. Інші USB NumPad мають працювати, але їх не перевіряли. Якщо NumPad має спільний USB-приймач із клавіатурою чи мишею, доступний лише звичайний режим.
</details>

<details>
<summary><b>Чому NumPad досі друкує цифри?</b></summary>

Увімкнено звичайний режим. Встанови usbipd-win і вибери **Без WSL** у **Налаштування → Підключення NumPad**.
</details>

<details>
<summary><b>Де зберігаються налаштування?</b></summary>

У `%LOCALAPPDATA%\NumDeckStudio`. Оновлення та видалення NumDeck їх не чіпають.
</details>

<details>
<summary><b>Як видалити NumDeck?</b></summary>

Через список установлених програм у Параметрах Windows.
</details>

## Збірка з коду

Потрібні 64-бітна Windows, .NET Framework 4.x і [Go](https://go.dev/dl/). Visual Studio не потрібна.

```powershell
git clone https://github.com/Xani4ka/NumDeckStudio.git
cd NumDeckStudio
powershell -ExecutionPolicy Bypass -File .\tools\Build-Setup.ps1
```

Програма й установник з'являться в `build\current`. Тести без WSL:

```powershell
powershell -ExecutionPolicy Bypass -Command "& .\tools\Test-Build.ps1 -SkipWsl"
```

## Участь у проєкті

Є помилка або ідея? [Створи issue](https://github.com/Xani4ka/NumDeckStudio/issues). Будова проєкту та правила для коду описані в [AGENTS.md](AGENTS.md) (російською).

## Подяки

- [Material Icons](https://github.com/google/material-design-icons) від Google, Apache 2.0
- [usbipd-win](https://github.com/dorssel/usbipd-win) для режиму «Тільки макроси»

## Автори

<a href="https://github.com/Xani4ka/NumDeckStudio/graphs/contributors"><img src="https://contrib.rocks/image?repo=Xani4ka/NumDeckStudio" alt="Автори"></a>

<div align="center">

<a href="#numdeck-studio">Нагору</a>

</div>
