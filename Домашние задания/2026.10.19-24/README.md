# ДЗ от 2026.10.19–24

[Открыть решение prjPasswordCreator.slnx](prjPasswordCreator/prjPasswordCreator.slnx)

Генератор написан с нуля на C# и .NET 10. В WinForms, WPF и MAUI можно создать группу от 1 до 100 паролей, выбрать длину от 8 до 128 символов и скопировать весь список. В каждом пароле есть хотя бы один символ из каждого выбранного набора. Общая библиотека использует `RandomNumberGenerator`.

| Проект | Назначение |
| --- | --- |
| `libPasswordCreator` | Генерация паролей и проверка настроек. |
| `cnsPasswordCreator` | Консольная версия. |
| `wfaPasswordCreator` | Приложение Windows Forms. |
| `wpfPasswordCreator` | Приложение WPF. |
| `mauiPasswordCreator` | Приложение .NET MAUI. |

Для запуска на Windows открой решение в Visual Studio и выбери `wfaPasswordCreator`, `wpfPasswordCreator` или `mauiPasswordCreator` как запускаемый проект. Для MAUI выбери «Windows Machine». Из папки `prjPasswordCreator` также можно запустить консольную версию:

```powershell
dotnet run --project cnsPasswordCreator -- 16 5 luds
```

Этот вызов печатает пять паролей длиной 16 символов со строчными и прописными буквами, цифрами и спецсимволами. Параметр `--help` показывает синтаксис.

## Условие

- Доработать учебный проект `prjPasswordCreator` («Генератор паролей»).
- Улучшить существующую библиотеку, консольную версию и Windows Forms. Рассмотреть добавление режимов и настроек.
- Реализовать отдельные версии для WPF и .NET MAUI.
