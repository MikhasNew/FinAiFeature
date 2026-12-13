# Ошибки сессии 2026-12: сводка, исправления, тестовое покрытие

Источники: ревью кода / UI / архитектуры / функционала, функциональные аудиты
(SMS-email-QR, обязательства-статистика, слой данных, сквозные сценарии),
сеанс на устройстве (чёрный экран Release). Базовый коммит до сессии: `1bfb2fc`.
Волны исправлений: `83d5d51` (диагностика P0/P1), кластеры A–H + Tier-3
(`5f385d5`…`df51453`), `294b84a` (чёрный экран), сессионные регресс-тесты — см. ниже.

Статусы тестов: **[есть]** — покрытие существовало после волн; **[новые]** — добавлены в `FinAiFeature.Tests/SessionRegressionTests.cs`; **[manual]** — не покрыто автотестами, причина указана.

## A. Диагностика, отзывы, скриншоты (приватность и целостность)

| Ошибка | Статус / тест |
|---|---|
| Отзыв «только скриншоты» молча прикреплял preview/breadcrumbs/context.json вопреки `AttachDiagnostics=false` | Исправлено (83d5d51). **[есть]** `SubmitFeedback_ScreenshotOnly_DoesNotAttachDiagnostics` |
| `LogFatal` писал запись трижды (Enqueue + WriteCritical + append) и терял crash-файл fire-and-forget | Исправлено. **[есть]** `LogFatal_WritesSingleMainLogRecordAndCrashFile` |
| Утечка `_pendingWrites` при DropOldest → Flush/Clear вечно ждали таймаут | Исправлено (Wait mode). **[есть]** `Overflow_FlushDoesNotBurnFullTimeout` |
| Экспорт ZIP не флашился перед копированием | Исправлено. **[manual]** — покрыто косвенно `Export_*` тестами; точного assert «свежая запись в ZIP» нет |
| Полный экспорт копировал логи как есть под текущим режимом приватности (Strict не переприменялся к старым записям); манифест врал | Исправлено (stream re-redact). **[есть]** `Export_ReRedactsLegacyLogsAndReplacesCorruptLines` |
| `Enabled=false` не останавливал breadcrumbs и submit | Исправлено. **[есть]** `Disabled_BreadcrumbAndAttachDiagnostics_AreIgnored` |
| Redactor пропускал кавыченные JSON-секреты `"token":"…"` | Исправлено. **[есть]** `RedactText_RemovesQuotedJsonSecrets` |
| Нет `cvv/cvc/pin/otp/jwt`, IBAN только uppercase, Amex 4-6-5 не покрыт | Исправлено. **[есть]** `RedactDictionary_RemovesCvvPinOtpJwtKeys`, `RedactText_RemovesLowercaseIbanAndSpacedAmex`, `RedactText_RemovesCvvPinOtpJwtSecrets` |
| `bank` не входил в Strict (доки обещали обратное); короткие фрагменты перематчивали ключи | Исправлено (`bank` добавлен). **[есть]** `StrictMode_RemovesFinancialFields` |
| Неизвестный `PrivacyMode` проваливался в Diagnostic (fail-open) | Исправлено → Strict. **[есть]** `Settings_UnknownPrivacyMode_FallsBackToStrict` |
| Поле контакта «Email или Telegram» превращалось в `[redacted]` | Исправлено (Telegram-only). **[manual]** — UI-текст, автотеста нет |
| Web-пикер читал файлы целиком до проверки размера; один большой файл хоронил всю пачку; отмена могла зависнуть | Исправлено (precheck, per-file reasons, timeout). **[manual]** — JS/browser, нет e2e |
| MAUI-пикер молча пропускал HEIC/нечитаемые файлы | Исправлено (отчёт по файлам). **[manual]** — нативный picker |
| Битый аттач ломал весь одиночный экспорт; упавший submit оставлял сиротские папки | Исправлено. **[есть]** `AttachmentPathTraversal_IsRejected` + exporter-тесты |
| Дайджест не читал одиночные ZIP, манифест игнорировался, распаковка без лимитов (zip-slip) | Исправлено. **[есть]** `BuildAsync_SingleFeedbackLayout_*`, `BuildAsync_ZipWithEscapingEntry_IsRejected`, `BuildAsync_CorruptSingleFeedback_FailsExplicitly` |
| `FeedbackStore`: AttachmentPath/Id без containment, операции в обход `_lock` | Исправлено. **[есть]** `AttachmentPathTraversal_IsRejected`, `ReadScreenshot_RejectsPathTraversal` |
| ZIP-имя с секундным разрешением коллидировало; синхронный IO на диспатчере; двойная генерация на Web | Исправлено (GUID, confirm, без pre-gen). **[manual]** — UI/файловая гонка |
| Полный ZIP молча включал все скриншоты | Исправлено (confirm со счётчиком). **[manual]** — диалог |
| Мёртвая настройка `AttachDiagnosticsByDefault` | Исправлено (подключена). **[manual]** — покрыто косвенно UpdateSettings-тестом |
| Retention: feedback/exports не чистились, crash-файлы без лимита, Clear оставлял ZIPы | Исправлено частично (Tier-3 caps). **[есть]** `WriteCriticalAsync_CrashFilesCappedAtMaxCrashFiles` |
| `ILogger` bridge терял scopes, EventId и structured state | Исправлено в этой волне. **[новые]** `ScopeEventIdAndStructuredState_ArePropagated`, `NestedScopes_AreOrderedOuterToInnerAndRemovedOnDispose` |
| Схема JSONL (`schema:1`) писалась, но никогда не проверялась при чтении | Исправлено в этой волне (gate на чтении). **[новые]** `JsonlLogStore_ReadRecent_SkipsFutureSchemaRecords`, `FeedbackStore_ReadAll_SkipsFutureSchemaRecords` |
| `ParentId` вложенной корреляции захватывался, но не эмитился в запись | Исправлено в этой волне. **[новые]** `NestedCorrelation_LogRecordCarriesParentCorrelationId` |
| `JsonlLogStore` конструктор мог бросить на старте (CreateDirectory) | Исправлено в этой волне. **[новые]** `JsonlLogStoreCtor_DoesNotThrow_WhenLogsDirectoryIsExistingFile` |
| `DiagnosticsLoggerProvider` double-gate Debug; correlation ParentId | Частично (см. выше). **[manual]** |
| Стор _redactor в JsonlLogStore — мёртвый код; crash-файлы без 64КБ cap | **[manual]** — дизайн: редакция на вызывающей стороне зафиксирована тестами `Apply_*` |

## B. Архитектура, хосты, EF

| Ошибка | Статус / тест |
|---|---|
| WebDebugger: страница Obligations падала без DI-регистраций | Исправлено (83d5d51 + shared registration). **[есть]** `HostParityTests.WebProfile_*` |
| Дублирование DI между хостами (дрифт) | Исправлено. **[есть]** `MauiProfile_*`, `WebProfile_*` |
| `QrCodeService` плодил HttpClient на экземпляр; заголовки текли между конфигами | Исправлено (per-request headers; фабрика откачена — см. H). **[есть]** `ApiHeaders_ArePerRequest_NotLeakedToSharedClient` |
| `ReceiptParser` синглтон со снапшотом конфига | Исправлено частично (factory от config). **[manual]** |
| `DiagnosticsService.Dispose/Flush` хостами не вызывался | **[manual]** — жизненный цикл хоста |
| EF-логгинг заявлен в доках, но не подключён (контексты без ILoggerFactory) | Отложено (Tier-3 skip, риск). **[manual]** |
| EF версии 8.0 (Core) vs 9.0 (хосты); ручная инжекция истории | Исправлено (Tier-3 unify 9.0). **[manual]** |
| Pending model changes: снапшот отстаёт от модели (`HasPendingModelChanges=true` проверено) | Принято сознательно: ConfigureWarnings ignore + healing. **[новые]** `Migrator_OnFreshDb_CompletesWithoutPendingChangesException` |
| Миграции только на одном пути; healing неполный (AddIndices/Debt) | Исправлено (единая точка + healing). **[есть]** `Migrator_EnsureCreatedDb_IsHealed`, `Migrator_LegacyCatsWithoutNewColumns_IsHealed`, `ObligationService_FirstTouchOnFreshDb_Works` |
| Healing не добавлял `DebtPayments.ExtraPrincipal` (миграция помечалась применённой по TransactionId) → «no such column: d1.ExtraPrincipal» на странице обязательств (найдено в device-отчёте 2026-12-13) | Исправлено. **[есть]** `Migrator_DebtPaymentsWithoutExtraPrincipal_IsHealed` |
| ErrorBoundary только вокруг Body; нет NotFound; recoverable ошибки как Fatal | Исправлено (NotFound + LogError). **[новые]** `Routes_BothHosts_DefineNotFound` (source-contract) |
| Crash-файлы без лимита количества | Исправлено (Tier-3 cap). **[есть]** `WriteCriticalAsync_CrashFilesCappedAtMaxCrashFiles` |
| Web export endpoints без аутентификации/loopback | Исправлено (loopback-only). **[manual]** — HTTP-хост |
| `MainViewModel` god-facade, ручной wiring, статики | Частично (shared DI). **[manual]** — рефакторинг отложен |
| Статики DiagnosticsRuntime/DatesRepositorio/ConfigurationManager; Web circuit leak | Частично. **[manual]** |
| Неймспейсы-ассембли врут; MudBlazor DateRange в интерфейсе | **[manual]** — отложено (механический rename = большой churn) |
| Мёртвый код (DatabaseBootstrapper, Reset, UnsupportedScreenshotPicker), вторая .sln | **[manual]** — гигиена |

## C. UI: фильтры, drawer, MCC, диалоги

| Ошибка | Статус / тест |
|---|---|
| MCC-синк затирал парное поле при промахе; clear воскрешал историю; дубли описаний ремапили код (5099/5199, 6010/6011) | Исправлено (Try-паттерн). **[есть]** `TryGetMcc*` (6 тестов) |
| FilterDrawer сбрасывал правки при ре-рендере родителя | Исправлено (sync только на переходе). **[manual]** — компонент, нет прямого теста |
| Keyboard-spacer: матчил switch/datepicker, работал мышью на десктопе, спейсер `55%` угаданный | Исправлено (text-like + coarse/visualViewport). **[manual]** — JS/WebView |
| Фокус drawer не управлялся (открытие/закрытие) | Исправлено Tier-3 (remember/restore + FocusAsync). **[новые]** `FilterDrawer_OnOpen_RemembersActiveElementForFocusRestore` |
| ≤600px drawer: хрупкий override ширины; safe-area сверху/справа не хватало | **[manual]** — визуально на устройстве |
| DECISION_LOG описывал другой механизм фокуса, чем в коде; autocomplete height не был реализован | Исправлено (лог актуализирован). **[manual]** |
| FeedbackDialog: превью `cover` обрезало края; base64 на каждый рендер; валидация только снекбаром; Submit во время пикинга | Исправлено. **[manual]** — компонент/JS |
| Diagnostics page: `.diagnostics-pre` не определён; `user-select:none` глобально; гонка аттачей; сбой загрузки = «пусто» | Исправлено (CSS, version-guard, error-state). **[manual]** — компонент |
| Две кнопки Save в Settings обе сохраняли всё | Исправлено в этой волне (одна кнопка). **[новые]** `Settings_HasSingleSaveButton` (source-contract) |
| Тёмная тема не персистилась | Исправлено. **[manual]** |
| QR-config недостижим; шаблонные страницы; битые icon-labels | Частично (NotFound добавлен). **[manual]** |

## D. Ingestion: SMS / email / QR

| Ошибка | Статус / тест |
|---|---|
| SMS без даты молча терялись | Исправлено (fallback sms.Time / карантин). **[есть]** `NoDateInText_FallsBackToSmsTimeEpoch`, `NoDateNoEpoch_*`, `RealSmsCorpus_*` |
| SMS без суммы создавали 0-покупки; fallback брал первую сумму (баланс) | Исправлено. **[есть]** `NoRecognizedSum_QuarantinedUnreachable`, `BalanceBeforeSum_ConfiguredSumStillChosen`, `ConfiguredPatternMiss_NoFirstAmountFallback` |
| Karta/Balance по whole-match вместо группы; баланс с пробелами → 0 | Исправлено. **[есть]** `KartaAndBalance_UseCaptureGroups_GroupedBalanceParsed` |
| Sender matching live≠bulk (case), без trim/+375 нормализации | Исправлено. **[есть]** `SenderNormalization_Matches`, `Parser_SenderCaseAndWhitespaceVariant_MatchesConfig` |
| Повторный init плодил подписки; закрытие диалога убивало live-listening (VM.Dispose trap) | Исправлено. **[есть]** `InitializeAsync_ThreeTimes_SingleSubscriptionAndSingleListen` |
| Dedup пропускал внутрибатчевые дубли; легитимные same-minute покупки дропались | Исправлено. **[есть]** `Dedup_IntraBatchExactDuplicates_CollapseToOne`, `Dedup_DistinctCardsSameMinuteSum_BothKeptFlaggedPotential`, `Dedup_AgainstPersistedExact_Dropped` |
| Email re-sync не идемпотентен (дубли расходов) | Исправлено (fingerprint store). **[есть]** `ProcessedStore_RemembersAcrossInstances_AndSelectsOldestFirst` |
| Суммы email `1 500,50`→`1`, `150,50`→`150` (regex+культура) | Исправлено (MoneyParser). **[есть]** `TryParse_*` (корпус), `SelectBestReceipt_LargerPdfTotalWinsOverTruncatedBody` |
| HTML-тела ломали regex; PDF страницы склеивались пробелами | Исправлено. **[есть]** `StripHtml_RemovesTagsDecodesEntities`, `ExtractReceiptsFromHtmlMessage_ParsesTotal` |
| Один битый MIME/PDF убивал весь батч; фейковый «успех» | Исправлено. **[есть]** `CorruptPdfAttachment_DoesNotKillBodyReceipt` |
| Скан только newest-20 без watermark | Исправлено минимально (processed + oldest-first). **[есть]** `ProcessedStore_*` |
| Матчинг чек↔транзакция sum±24h без порядка/валюты/типа | Исправлено (scoring). **[есть]** `Matcher_ClosestInTimeWins`, `Matcher_AmbiguousCandidates_NotAutoAttached`, `Matcher_DepositNeverReceivesExpenseReceipt`, `Matcher_DatelessReceipt_Quarantined` |
| QR: все ошибки → null; zero-total = «успех» | Исправлено (typed errors). **[есть]** `QrDetailed_Http500_ReturnsTypedErrorNotNullSuccess`, `QrDetailed_ZeroTotal_IsNotSuccess` |
| QR retry затирал Description и мог обнулить сумму | Исправлено. **[есть]** `RetryMerge_PreservesExistingDescriptionAndSumWhenReceiptMissingFields` |
| Pending retry только для 24-hex; URL/FNS не повторялись | Исправлено. **[есть]** `PendingQrClassifier_CoversUrlFnsHex` |
| FNS-парсер узкий (нет-секунд t=, запятая в s=, fn/i/fp) | Исправлено. **[есть]** `FnsParser_Variants_ExtractDateSumFnFdFp` |
| `ServerCertificateValidationCallback => true` (MITM) | Исправлено (убран). **[manual]** — транспорт |
| inference/sendermatching case-sensitive; null-config NRE | Исправлено частично. **[есть]** `Parser_SenderCaseAndWhitespaceVariant_*` |
| Даты чеков отсутствовали → year-0001/сейчас | Исправлено. **[есть]** `Matcher_DatelessReceipt_Quarantined` |
| Нет cancellation/timeout в ingestion | **[manual]** — отложено |
| OAuth refresh-only не синкался, но рапортовал успех; null expiry | **[manual]** — частично исправлено в волне C |
| Ownership: секреты plaintext + allowBackup | **[manual]** — политика бэкапа не реализована |

## E. Данные, конфиг, экспорт, миграции

| Ошибка | Статус / тест |
|---|---|
| Экспорт терял чеки и обязательства; падал по циклу графа | Исправлено (DTO). **[есть]** `Backup_RoundTrip_RestoresItemsReceiptsObligations_IdsZeroed` |
| Реимпорт своего экспорта падал по PK-конфликту целиком | Исправлено (Ids→0). **[есть]** тот же round-trip тест |
| PDF-импорт игнорировал неуспех сохранения; счётчики врали | Исправлено. **[есть]** косвенно (DataLayer тесты) |
| Конфиг писался нетранзакционно; битый JSON = кирпич на старте (Lazy кэширует исключение) | Исправлено (temp+replace+.bak). **[есть]** `Config_TruncatedPrimary_FallsBackToBackup`, `Config_BothCorrupt_LoadsEmbeddedDefaults` |
| HardReset при SQLITE_BUSY с диагнозом «malformed», удалял без бэкапа | Исправлено. **[есть]** `DatabaseHealth_BusyClassification_BusyIsNotMalformed`, `DatabaseHealth_GarbageFile_IsMalformed`, `HardReset_RenamesToRecoverableCorruptFile_IncludingJournal` |
| DeleteItem memory-first, ошибки глотались → фантомные удаления | Исправлено. **[есть]** `DeleteItem_DbFailure_RollsBackMemoryAndReports` |
| UpdateItemValue: fire-and-forget child, сплит не транзакционен | Исправлено. **[есть]** `UpdateItemValue_Split_PersistsParentAndChild` |
| SaveReceipt двухфазный, молча терял чек | Исправлено. **[есть]** `SaveReceipt_Failure_KeepsOldReceipt` |
| ResetToDefault сиротил DI-инстансы (токены терялись) | Исправлено. **[есть]** `Config_ResetToDefault_PreservesObjectIdentity` |
| ClearDatabase не трогал обязательства | **[manual]** — проверено ручным аудитом |
| PDF-выписка: парсер давал 0 строк (заголовок `Номеркарты` ≠ `Номер карты`; всегда configs[0]) | Исправлено. **[есть]** `PdfHeaderMatch_IsWhitespaceNormalized`, `RealStatementPdf_Parses77Operations` (local-data) |
| Stale-cache load guard прятал внешнюю потерю БД | **[manual]** — дизайн-решение зафиксировано |
| Конкурентные сохранения конфига (lost updates) | Частично. **[manual]** |

## F. Обязательства, статистика, фильтры, дубли

| Ошибка | Статус / тест |
|---|---|
| Калькулятор: overflow на экстремальных входах; отрицательная амортизация маскировалась | Исправлено. **[есть]** `Schedule_ExtremeRateTerm_ThrowsValidationNotOverflow`, `Create_ExtremeInputs_ThrowsValidationError` |
| Платежи нельзя было исправить/удалить/датировать; PaidAt kind | Исправлено. **[есть]** `UpdatePayment_BackdateAndAmount_*`, `DeletePayment_*` |
| Тихий фриз полей при update после первого платежа | Исправлено (сигнал вызывающему). **[есть]** `UpdateAsync_ChangesMetadataButPreservesScheduleAfterPayments` |
| Нет связи платёж↔транзакция | Исправлено (FK-подсказки). **[есть]** `RecordPayment_WithTransactionId_PersistsLink_AndSuggestsCandidates` |
| Напоминания не срабатывали по просроченным / созданным после 9:00 | Исправлено (catch-up). **[есть]** `Reminder_OverdueInstallment_GetsImmediateCatchUp`, `Reminder_DueTodayCreatedAt10_GetsCatchUp` |
| Дефолтный платёж из HashSet (произвольный) | Исправлено. **[есть]** `DefaultInstallment_IsEarliestDueUnpaid` |
| Нет archive/complete жизненного цикла | Исправлено. **[есть]** `Archive_SettledObligation_*` |
| Статистика: пустой фильтр оставлял старые DTO | Исправлено. **[есть]** `ClearStats_EmptyResult_ResetsAllDtos` |
| Предыдущий период по подмножеству фильтров | Исправлено. **[есть]** `PrevPeriod_UsesSamePredicateIncludingAmountFilter` |
| % категорий от смешанного знаменателя; знак группы по первому элементу | Исправлено. **[есть]** `CategoryPercent_UsesSameSignDenominator` |
| Prediction: баланс из отфильтрованного; день-31 в феврале пропускался (catch{}) | Исправлено. **[есть]** `Prediction_BalanceComesFromUnfilteredItems`, `Prediction_Day31Payday_ClampsToFeb28` |
| Dynamics бакеты теряли финальную микросекунду месяца | Исправлено. **[есть]** `Dynamics_MonthBucketsIncludeFractionalSecondsAtBoundary` |
| Мёртвый MCC-фильтр; сетьтеры не обновляли состояние | Исправлено. **[есть]** `MccFilter_AppliesCodeFilter` |
| Категория equals при autocomplete-contains; фильтры без trim; тег-подстрока | Исправлено. **[есть]** `CategoryFilter_ContainsTrimmedPartial`, `TagFilter_TokenEquality_NotSubstring` |
| Глобальный поиск не находил суммы в формате UI | Исправлено. **[есть]** `GlobalSearch_FindsF2AmountAndIsoDate` |
| Авторазрешение дублей удаляло легитимные транзакции | Исправлено (строгие критерии). **[есть]** `Resolver_DistinctCards_NotGrouped`, `Resolver_DistinctMerchants_NotGrouped`, `Resolver_SeverityPerPair_*`, `Resolver_TrueDuplicates_Grouped_KeeperPrefersUserEdited` |
| Валюта не хранится (суммирование BYN+RUB); float→decimal | Decimal сделано; валюта отложена. **[manual]** |

## G. Сценарии и хосты

| Ошибка | Статус / тест |
|---|---|
| Create-диалог открывался read-only, Save без валидации (0-суммы) | Исправлено. **[есть]** `CreateItem_NonPositiveSum_RejectedBeforeSave`, `FinItemPage_SumFieldReadOnly_FollowsEditableParameter` |
| Отказ SMS-разрешения блокировал загрузку существующих данных | Исправлено. **[есть]** `Initialize_PermissionDenied_StillLoadsDbItems` |
| Оптимистичное удаление без отката | Исправлено. **[есть]** `DeleteTransactions_DbFailure_RollsBackAndReportsZero` |
| Web pull-to-refresh: ложный успех при no-op SMS | Исправлено. **[есть]** `ProcessSmsData_WebHost_ReportsSmsUnavailable_NotFalseSuccess`, `WebSmsReader_ReportsUnavailable` |
| Web файловые сценарии = серверная ФС молча | Частично (лейбл debug-mode). **[manual]** |
| Two Save buttons (см. C) | Исправлено в этой волне. **[новые]** source-contract выше |
| `ShowInputDialog` стабы, модальные тосты MAUI | **[manual]** |

## H. Сессионные баги устройства (чёрный экран)

| Ошибка | Статус / тест |
|---|---|
| Release не запускался: `Microsoft.Extensions.Http` не бандлился в MAUI APK, резолв `IHttpClientFactory` ронял первый рендер | Исправлено (`294b84a`): фабрика убрана из Core/DI. **[новые]** `CoreAssembly_DoesNotReferenceMicrosoftExtensionsHttp`, `UiAssembly_DoesNotReferenceMicrosoftExtensionsHttp`, `QrService_ResolvesFromSharedRegistration_WithoutHttpClientServices`, `QrCodeServiceSource_DoesNotUseHttpClientFactory` |
| Первый запуск после EF9-unify: долгая миграция/хилинг на реальной БД выглядела как зависание; force-stop прерывал применение | Миграции применены, старт ~секунды. **[новые]** `Migrator_OnFreshDb_CompletesWithoutPendingChangesException` (гард даунгрейда warning); генерация снапшота — отложена до доступности ef-tooling |

## Осталось без автотестов (сознательно)

- Android-специфика: live SMS listener, AdjustPan+клавиатура, алармы/Doze напоминаний, permission-диалоги, file/sharer pickers — device-manual чеклист.
- EF snapshot pending changes (`HasPendingModelChanges=true`): нужен `dotnet ef migrations add` при доступном тулинге; сейчас работает healing + ignore-warning, что и охраняет тест выше.
- EF-logging через `IDbContextFactory` — отложено по риску (~30 мест создания контекстов).
- Неймспейс-rename и god-facade рефакторинг — отложены; частично страхуются HostParity-тестами.
- Perf (10k–50k строк), concurrency под нагрузкой, kill-mid-write на устройстве — manual.
- Настройки clone-edit, валюта транзакций, soft-delete дублей — решения §5 отложили на отдельные волны.
