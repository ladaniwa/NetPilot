using System.Globalization;

namespace NetPilot.UI;

internal sealed class UiText(string language)
{
    public CultureInfo Culture { get; } = CultureInfo.GetCultureInfo(language == "en" ? "en-US" : "ru-RU");

    public string this[string key] => labels.TryGetValue(key, out var value)
        ? (language == "en" ? value.En : value.Ru)
        : key;

    private static readonly Dictionary<string, (string Ru, string En)> labels = new(StringComparer.Ordinal)
    {
        ["Monitor"] = ("Мониторинг сети", "Network monitor"),
        ["Settings"] = ("Настройки", "Settings"),
        ["Export"] = ("Экспорт CSV", "Export CSV"),
        ["Adapters"] = ("Подключения", "Connections"),
        ["Overview"] = ("Обзор", "Overview"),
        ["Network"] = ("Параметры сети", "Network details"),
        ["Waiting"] = ("Ожидание замеров", "Waiting for samples"),
        ["Offline"] = ("Нет подключения", "Disconnected"),
        ["NoAdapter"] = ("Интерфейсы не найдены", "No interfaces detected"),
        ["Pending"] = ("Ожидание данных", "Waiting for data"),
        ["Traffic"] = ("Трафик", "Traffic"),
        ["Window"] = ("Последние 60 секунд", "Last 60 seconds"),
        ["MinuteAgo"] = ("−60 с", "−60 s"),
        ["Now"] = ("Сейчас", "Now"),
        ["Download"] = ("Приём", "Download"),
        ["Upload"] = ("Передача", "Upload"),
        ["RateUnit"] = ("Мбит/с", "Mbps"),
        ["Ping"] = ("Задержка", "Latency"),
        ["Jitter"] = ("Джиттер", "Jitter"),
        ["Loss"] = ("Потери", "Loss"),
        ["Ms"] = ("мс", "ms"),
        ["Session"] = ("Текущая сессия", "Current session"),
        ["Duration"] = ("Длительность", "Duration"),
        ["Received"] = ("Получено", "Received"),
        ["Sent"] = ("Отправлено", "Sent"),
        ["Details"] = ("Подключение", "Connection"),
        ["Addresses"] = ("IP-адреса", "IP addresses"),
        ["Gateways"] = ("Шлюзы", "Gateways"),
        ["Route"] = ("Маршрут до 1.1.1.1", "Route to 1.1.1.1"),
        ["Probe"] = ("Проба 1.1.1.1", "Probe to 1.1.1.1"),
        ["Events"] = ("События сети", "Link events"),
        ["NoEvents"] = ("Новые события появятся здесь.", "New events will appear here."),
        ["Suitability"] = ("Оценка качества", "Connection quality"),
        ["Gaming"] = ("Игры", "Gaming"),
        ["Downloads"] = ("Загрузки", "Downloads"),
        ["Streaming"] = ("Стриминг", "Streaming"),
        ["Insufficient"] = ("Мало данных", "Insufficient data"),
        ["Suitable"] = ("Стабильно", "Stable"),
        ["PacketLoss"] = ("Потери пакетов", "Packet loss"),
        ["HighJitter"] = ("Высокий джиттер", "High jitter"),
        ["HighLatency"] = ("Высокая задержка", "High latency"),
        ["Heuristic"] = ("По задержке, джиттеру и потерям. Пропускная способность не измеряется.",
            "Based on latency, jitter and loss. Available bandwidth is not measured."),
        ["Online"] = ("Интернет доступен", "Internet reachable"),
        ["Down"] = ("Отключён", "Link down"),
        ["Disabled"] = ("Пробы выключены", "Probes disabled"),
        ["Unverified"] = ("Доступ не проверен", "Reachability unverified"),
        ["NoRoute"] = ("Нет маршрута", "No route"),
        ["Timeout"] = ("Проба без ответа", "Probe timed out"),
        ["Tunnel"] = ("Туннель", "Tunnel"),
        ["Other"] = ("Другой тип сети", "Other network"),
        ["Language"] = ("Язык", "Language"),
        ["Theme"] = ("Тема", "Theme"),
        ["System"] = ("Системная", "System"),
        ["Light"] = ("Светлая", "Light"),
        ["Dark"] = ("Тёмная", "Dark"),
        ["Interval"] = ("Интервал обновления, с (1–30)", "Update interval, s (1–30)"),
        ["Retention"] = ("Хранение истории, дней (1–90)", "History retention, days (1–90)"),
        ["EnableProbes"] = ("Проверять доступ к 1.1.1.1", "Check reachability to 1.1.1.1"),
        ["Alias"] = ("Имя интерфейса в NetPilot", "Interface name in NetPilot"),
        ["AliasHint"] = ("Пустое поле восстанавливает системное имя.", "Leave empty to restore the system name."),
        ["ApplyAlias"] = ("Применить имя", "Apply name"),
        ["Save"] = ("Сохранить", "Save"),
        ["Cancel"] = ("Отмена", "Cancel"),
        ["Saved"] = ("Настройки сохранены.", "Settings saved."),
        ["SaveError"] = ("Не удалось сохранить настройки.", "Could not save settings."),
        ["Exported"] = ("CSV сохранён.", "CSV exported."),
        ["ExportError"] = ("Не удалось сохранить CSV.", "Could not export CSV."),
        ["Csv"] = ("Файлы CSV", "CSV files"),
        ["ValidationError"] = ("Проверьте диапазоны интервала и срока хранения.", "Check the interval and retention ranges."),
        ["StorageError"] = ("Ошибка доступа к локальной истории.", "Local history storage error."),
        ["NetworkError"] = ("Не удалось получить часть сетевых данных.", "Some network data could not be collected."),
        ["MonitorError"] = ("Мониторинг завершился с ошибкой.", "Monitoring stopped due to an error.")
    };
}
