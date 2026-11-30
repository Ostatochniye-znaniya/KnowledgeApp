# KnowledgeApp - автоматизированная проверка остаточных знаний
Добро пожаловать в проект KnowledgeApp - Web-приложение для автоматизированной системы проведения процедуры проверки остаточных знаний студентов Московского Политехнического Университета.

Для получения вводной информации по разработке проекта смотрите вики проекта:

https://github.com/Ostatochniye-znaniya/KnowledgeApp/wiki

## Серверная статистика

API доступен по `/csh/api/Statistics`:

- `GET GetFilters` — семестры;
- `GET GetSummary?semesterId=&facultyId=&departmentId=` — факультеты → кафедры → учебные программы (`studyPrograms`) → группы;
- `GET GetDepartmentDetails?semesterId=&departmentId=` — учебные программы и группы выбранной кафедры.

Дерево строится из справочников факультетов, кафедр, программ и групп, а не только из тестирований. На группу всегда запланировано два отчёта: электронный и бумажный, в том числе при `requiresPaperReports=false`. Этот флаг передаёт настройки приказа, но не изменяет план статистики. У всех узлов одинаковые счётчики: `groupCount`, `expectedReports`, `submittedReports`, `eReportDone`, `pReportDone`, `eReportRemarks`, `pReportRemarks`. Родительские счётчики равны сумме дочерних; `expectedReports = 2 * groupCount`, `submittedReports = eReportDone + pReportDone`. Поля дисциплин, занятий и расчётных профилей в контракт статистики больше не входят.

Статусы форм группы: `done`, только если форма выполнена у каждого тестирования группы в выбранном семестре; иначе `remarks`, если по форме есть отклонение; иначе `pending`. Группа без тестирований и тестирование без отчёта остаются `pending`. Отклонённый отчёт не завершает электронную форму; бумажная форма завершается только по `DoneInPaperForm=true`. Количество дисциплин/тестирований не увеличивает число ожидаемых или сданных отчётов группы.

Статистика требует аутентифицированный `ClaimsPrincipal` с role claims (`ClaimTypes.Role`) и организационными claims `faculty_id` / `department_id`:

- ЛПР и администратор видят университет; факультет/кафедра из их профиля автоматически не применяются, но явные query-фильтры разрешены.
- Декан (`Rod`) видит свой `faculty_id` без ограничения кафедрой из профиля.
- Заведующий (`Hod`), ответственный за подразделение и преподаватель ограничены своим `department_id`.
- Query-параметры не расширяют серверную область доступа. Отсутствующая/несуществующая обязательная область или чужая кафедра в детализации дают `403`; для ЛПР/администратора/декана детализация требует явно выбранную кафедру (`400` при отсутствии).

`TEST_FACULTY_ID` / `TEST_DEPARTMENT_ID` из временного `TestCurrentUserProvider` не определяют область статистики. MOCK-авторизация пригодна для локального демо (`MOCK_AUTH_ENABLED=true`, заголовок `X-Mock-Role: Lpr`, `Rod`, `Hod` или `Admin`). В текущем сервере настроена только mock authentication scheme: при выключенном mock реальная схема должна отдельно предоставить проверенный principal и перечисленные claims; данные `/Auth/me` сами по себе не аутентифицируют запрос статистики.

### Запуск и проверки

Из каталога `KnowledgeApp` (SDK .NET 8 или совместимый более новый SDK):

```sh
dotnet run --project KnowledgeApp.API/KnowledgeApp.API.csproj
dotnet test KnowledgeApp.UnitTests/KnowledgeApp.UnitTests.csproj --filter FullyQualifiedName~StatisticsCalculationsTests
dotnet test KnowledgeApp.IntegrationTests/KnowledgeApp.IntegrationTests.csproj --filter FullyQualifiedName~StatisticsApiTests
```

Для API требуются настроенные подключение MySQL и окружение проекта. Интеграционные тесты сами поднимают `mysql:9.1` через Testcontainers, поэтому Docker Engine должен работать; тесты используют отдельную БД, сбрасываемую перед каждым тестом.
