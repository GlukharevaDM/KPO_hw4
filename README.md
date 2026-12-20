# ВышМаркет

КПО — домашнее задание № 4.

Глухарева Дарья Михайловна, БПИ-258.

Учебная микросервисная система оформления и асинхронной оплаты заказов.
Используются условные денежные единицы, без подключения реальных
платёжных систем.

## 1. Запуск проекта

Необходимы Docker и Docker Compose. Для локальной сборки и unit-тестов
требуется .NET SDK 10, для интеграционных тестов — Python 3.

Linux / WSL:

    ./run.sh

Windows / PowerShell:

    .\run.ps1

Альтернативный запуск:

    docker compose up -d --build --wait

После запуска доступны:

- Swagger UI: http://localhost:8081/swagger/index.html
- API Gateway: http://localhost:8081
- Healthcheck: http://localhost:8081/health

Остановка с сохранением данных:

    docker compose down

## 2. Архитектура

~~~mermaid
flowchart LR
    Client["Client"] --> Gateway["API Gateway"]
    Gateway --> Orders["Orders Service"]
    Gateway --> Payments["Payments Service"]
    Orders --> OrdersDB[("Orders PostgreSQL")]
    Payments --> PaymentsDB[("Payments PostgreSQL")]
    Orders -->|PaymentRequested| Rabbit["RabbitMQ"]
    Rabbit -->|PaymentRequested| Payments
    Payments -->|PaymentCompleted| Rabbit
    Rabbit -->|PaymentCompleted| Orders
~~~

Система состоит из трёх независимых приложений ASP.NET Core.

### API Gateway

Используется YARP Reverse Proxy. Gateway выполняет маршрутизацию
HTTP-запросов и предоставляет Swagger UI. Бизнес-логика и доступ
к базам данных отсутствуют.

### Orders Service

Отвечает за создание заказа, получение списка заказов пользователя,
получение отдельного заказа, публикацию запроса на оплату и обработку
результата оплаты.

### Payments Service

Отвечает за создание счёта, пополнение счёта, получение баланса,
обработку запросов на оплату и публикацию результата оплаты.

Каждый бизнес-сервис владеет собственной базой PostgreSQL.
Прямые обращения к базе данных другого сервиса отсутствуют.

Взаимодействие Orders и Payments при оплате осуществляется
через RabbitMQ, а не через синхронные HTTP-запросы.

## 3. Структура проекта

    KPO_hw4/
    ├── Gateway/
    ├── Orders/
    │   ├── Domain/
    │   ├── Application/
    │   ├── Infrastructure/
    │   └── Program.cs
    ├── Payments/
    │   ├── Domain/
    │   ├── Application/
    │   ├── Infrastructure/
    │   └── Program.cs
    ├── Shared/
    │   ├── Domain/
    │   ├── Infrastructure/
    │   ├── Messaging/
    │   └── Web/
    ├── Tests/
    ├── scripts/
    ├── VyshMarket.sln
    ├── docker-compose.yml
    ├── postman_collection.json
    ├── run.sh
    ├── run.ps1
    └── test.sh

Domain содержит сущности и типы предметной области.
Application содержит прикладные сценарии и интерфейсы.
Infrastructure содержит реализации доступа к PostgreSQL.
HTTP-граница реализована через Minimal API.

Program.cs выступает Composition Root и настраивает Dependency
Injection при запуске приложения.

Shared содержит общие контракты сообщений, Value Objects
и переиспользуемую техническую инфраструктуру. Доменное
поведение Orders и Payments разделено.

## 4. REST API

Идентификатор пользователя передаётся параметром user_id
типа UUID.

| Метод | URL | Назначение | Успех |
|---|---|---|---|
| POST | /accounts | Создать счёт | 201 |
| POST | /accounts/top-up | Пополнить счёт | 200 |
| GET | /accounts/balance | Получить баланс | 200 |
| POST | /orders | Создать заказ | 202 |
| GET | /orders | Получить список заказов | 200 |
| GET | /orders/{id} | Получить статус заказа | 200 |

Создание заказа возвращает HTTP 202 Accepted.
Операция оплаты не блокирует HTTP-запрос.

Ошибки предметной области, отсутствие ресурсов и временная
недоступность базы данных обрабатываются централизованно
через IExceptionHandler и Problem Details.

В endpoints отсутствует дублирование обработки исключений.

## 5. Сценарий оформления заказа

~~~mermaid
sequenceDiagram
    participant U as Пользователь
    participant O as Orders
    participant OD as Orders DB
    participant R as RabbitMQ
    participant P as Payments
    participant PD as Payments DB

    U->>O: POST /orders
    O->>OD: BEGIN
    O->>OD: INSERT order NEW
    O->>OD: INSERT outbox
    O->>OD: COMMIT
    O-->>U: 202 Accepted
    O->>R: PaymentRequested
    R-->>O: Publisher Confirm
    R->>P: Delivery
    P->>PD: BEGIN
    P->>PD: INSERT inbox
    P->>PD: Claim order_id
    P->>PD: Atomic debit
    P->>PD: INSERT outbox
    P->>PD: COMMIT
    P-->>R: ACK
    P->>R: PaymentCompleted
    R-->>P: Publisher Confirm
    R->>O: Delivery
    O->>OD: Update order status
    O->>OD: COMMIT
    O-->>R: ACK
    U->>O: GET /orders/id
    O-->>U: FINISHED / CANCELLED
~~~

Заказ имеет три возможных статуса:

- NEW — создан и ожидает оплаты;
- FINISHED — оплата выполнена успешно;
- CANCELLED — оплата не прошла.

При недостаточном балансе или отсутствии счёта заказ
переходит в CANCELLED.

Переход из терминального статуса обратно в NEW невозможен.
Повторная попытка покупки оформляется новым заказом.

## 6. Transactional Outbox

Проблема двойной записи возникает, если сохранение бизнес-объекта
в базе данных и отправка сообщения в брокер выполняются независимо.

Например, заказ может быть сохранён, но отправка PaymentRequested
завершится ошибкой. Такой заказ останется без оплаты.

В данной системе Order и запись Outbox создаются внутри
одной локальной транзакции PostgreSQL.

Отдельный фоновый сервис OutboxPublisher:

1. Выбирает необработанное сообщение.
2. Блокирует строку через FOR UPDATE SKIP LOCKED.
3. Публикует сообщение в RabbitMQ.
4. Ожидает publisher confirm.
5. Сохраняет sent_at.
6. Завершает транзакцию.

Если публикация завершается ошибкой, транзакция откатывается,
а запись остаётся доступной для повторной отправки.

При сбое после публикации, но до сохранения sent_at сообщение
может быть отправлено повторно. Это допустимо в семантике
at-least-once.

Аналогичный Outbox используется в Payments для надёжной отправки
PaymentCompleted.

## 7. Transactional Inbox

Payments сохраняет MessageId входящего события в таблице Inbox.

Первичный ключ message_id не позволяет зарегистрировать одно
сообщение дважды.

Inbox, результат платежа, изменение баланса и соответствующая
запись Outbox сохраняются в общей локальной транзакции PostgreSQL.

Если обработка завершилась до COMMIT ошибкой, все изменения
откатываются.

Если процесс завершился после COMMIT, но до ACK, RabbitMQ
доставит сообщение повторно. Обработчик обнаружит существующий
MessageId и не выполнит списание повторно.

Orders также использует Inbox для идемпотентной обработки
результатов оплаты.

## 8. Effectively exactly once

В RabbitMQ используется доставка at-least-once.
Повторная доставка сообщения является допустимой.

Однократный бизнес-эффект достигается двумя уровнями
дедупликации.

### Транспортный уровень

Уникальный MessageId в Inbox обеспечивает защиту от повторной
обработки одного события.

### Бизнес-уровень

В таблице payments OrderId является первичным ключом.

Даже если для одного заказа поступят два события с разными
MessageId, только одна транзакция сможет зарегистрировать
платёж и выполнить списание.

При повторном запросе проверяется соответствие UserId
и суммы существующему платежу.

Effectively exactly once обеспечивается для операции списания
по конкретному заказу, а не для количества доставок сообщения.

## 9. Конкурентный доступ к балансу

Суммы хранятся в целых минимальных денежных единицах.
Для представления суммы используется Value Object Money.

Пополнение выполняется атомарным SQL-запросом:

    UPDATE accounts
    SET balance = balance + @amount
    WHERE user_id = @user
        AND balance <= @max - @amount
    RETURNING balance;

Списание выполняется атомарным SQL-запросом:

    UPDATE accounts
    SET balance = balance - @amount
    WHERE user_id = @user
        AND balance >= @amount;

Проверка достаточности баланса и изменение его значения
выполняются одной SQL-командой.

PostgreSQL сериализует конкурирующие обновления одной строки;
при Read Committed условие WHERE повторно проверяется после
ожидания конкурентной транзакции.

Это исключает lost update и не позволяет списать средства
при недостаточном балансе.

Не используется небезопасная последовательность SELECT,
вычисление нового баланса в приложении, UPDATE.

Дополнительные CHECK-ограничения защищают целостность данных.

## 10. RabbitMQ и гарантии доставки

Используются две durable-очереди:

- market.payment.requested;
- market.payment.completed.

Сообщения persistent, публикация выполняется с mandatory routing
и publisher confirms.

После обработки сообщения ACK отправляется только после
успешного завершения локальной транзакции.

При временной недоступности брокера фоновые сервисы повторно
подключаются к RabbitMQ.

Для некорректных сообщений предусмотрены dead-letter очереди:

- market.payment.requested.dead;
- market.payment.completed.dead.

Данные брокера и баз PostgreSQL сохраняются в именованных
Docker volumes.

## 11. Отказоустойчивость

| Сбой | Поведение системы |
|---|---|
| RabbitMQ недоступен | Заказ сохраняется вместе с Outbox |
| Payments недоступен | Заказ остаётся в NEW до восстановления |
| Сбой до COMMIT | Локальная транзакция откатывается |
| Сбой после COMMIT, до ACK | Повторная доставка, Inbox предотвращает повторный эффект |
| Сбой после публикации, до sent_at | Outbox повторно отправляет сообщение |
| Недостаточно средств | Заказ CANCELLED |
| Дубликат с новым MessageId | Уникальность OrderId предотвращает повторное списание |
| Повторный результат оплаты | Терминальный статус заказа не изменяется |

После восстановления доступности инфраструктуры обработка
корректных сообщений автоматически продолжается.

## 12. Принципы и паттерны проектирования

Применяются:

- Single Responsibility Principle;
- Dependency Inversion Principle;
- Dependency Injection;
- Repository;
- Value Object;
- Transactional Outbox;
- Transactional Inbox;
- Idempotent Consumer;
- централизованная обработка HTTP-исключений.

Каждый интерфейс располагается в отдельном файле.

## 13. Демонстрация API

Swagger UI доступен по адресу:

http://localhost:8081/swagger/index.html

Также предоставляется postman_collection.json.

Коллекция покрывает все операции API, создаёт тестовый счёт,
пополняет его, оформляет успешный и неуспешный заказы.

Пример ручного запуска из WSL:

    USER_ID=$(python3 -c 'import uuid; print(uuid.uuid4())')

    curl -i -X POST \
      "http://localhost:8081/accounts?user_id=$USER_ID"

    curl -i -X POST \
      "http://localhost:8081/accounts/top-up?user_id=$USER_ID" \
      -H 'Content-Type: application/json' \
      -d '{"amount":1000}'

    curl -i -X POST \
      "http://localhost:8081/orders?user_id=$USER_ID" \
      -H 'Content-Type: application/json' \
      -d '{"amount":250,"description":"Notebook"}'

    curl -s \
      "http://localhost:8081/orders?user_id=$USER_ID"

    curl -s \
      "http://localhost:8081/accounts/balance?user_id=$USER_ID"

После завершения оплаты ожидаемый баланс — 750.

## 14. Тестирование

Unit-тесты:

    dotnet test VyshMarket.sln

Сбор покрытия:

    dotnet test VyshMarket.sln --collect:"XPlat Code Coverage"

Интеграционные тесты на работающих PostgreSQL, RabbitMQ
и HTTP-сервисах:

    python3 scripts/integration.py

Запуск всех проверок:

    ./test.sh

Unit-тесты проверяют валидацию идентификаторов и денежных
величин, создание заказов, Application-сценарии и обработчики
сообщений через fake-репозитории.

Интеграционные проверки включают:

- все шесть операций REST API;
- успешную и неуспешную оплату;
- изоляцию заказов пользователей;
- повторную обработку события с прежним MessageId;
- обработку того же OrderId с новым MessageId;
- повторную доставку результата платежа;
- параллельное пополнение баланса;
- конкурентное списание средств;
- остановку и восстановление RabbitMQ;
- остановку и восстановление Payments.

При проверке 20 заказов стоимостью 10 с исходным балансом 100
успешно оплачиваются ровно 10 заказов, остальные отменяются.

Интеграционный скрипт создаёт отдельные тестовые UUID и временно
останавливает локальные контейнеры RabbitMQ и Payments.

В ходе локального тестирования интеграционные сценарии прошли
успешно: ALL INTEGRATION SCENARIOS PASSED.

## 15. Ограничения

Система является учебной.

Передача user_id имитирует готовую инфраструктуру
идентификации пользователя. Реальная авторизация
не реализована.

Используется один экземпляр RabbitMQ с постоянным томом,
а не кластер высокой доступности. Полная физическая потеря
данных не покрывается гарантиями системы.

Демонстрационные учётные данные контейнеров заданы в
Docker Compose.

Идемпотентность гарантируется для обработки события оплаты
одного заказа. Повторный HTTP-запрос на создание заказа
создаёт новый заказ. Остатки товаров не моделируются.

Inbox и Outbox сохраняются для аудита. Политика архивирования
и очистки записей находится за пределами задания.

## 16. Использование ИИ

ИИ использовался для обсуждения архитектуры, объяснения
принципов проектирования, подготовки кода, тестовых сценариев,
анализа ошибок и формирования документации.

## 17. Источники

- RabbitMQ — Publisher Confirms:
  https://www.rabbitmq.com/tutorials/tutorial-seven-dotnet

- PostgreSQL — Transaction Isolation:
  https://www.postgresql.org/docs/17/transaction-iso.html
