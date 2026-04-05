const state = {
    imports: [],
    currentImportId: null,
    forecast: null
};

const numberFormatter = new Intl.NumberFormat("ru-RU", {
    maximumFractionDigits: 2
});

document.addEventListener("DOMContentLoaded", async () => {
    document.getElementById("reloadBtn")?.addEventListener("click", async () => {
        await loadImports(true);
    });

    document.getElementById("importSelect")?.addEventListener("change", async (event) => {
        const importId = Number(event.target.value);
        state.currentImportId = importId;
        await loadDashboard(importId);
    });

    document.getElementById("runForecastBtn")?.addEventListener("click", async () => {
        if (!state.currentImportId) return;
        await loadForecast(state.currentImportId);
    });

    await loadImports(false);
});

async function apiGet(url) {
    const response = await fetch(url);

    if (!response.ok) {
        const text = await response.text();
        throw new Error(`Ошибка ${response.status}: ${text}`);
    }

    return await response.json();
}

async function loadImports(keepSelection) {
    const select = document.getElementById("importSelect");
    const meta = document.getElementById("importMeta");

    select.innerHTML = "";
    meta.innerHTML = `<div class="empty">Загрузка списка импортов...</div>`;

    try {
        const data = await apiGet("/api/imports?take=200");
        state.imports = data.items ?? [];

        if (!state.imports.length) {
            renderEmptyState("Импорты пока не найдены.");
            return;
        }

        for (const item of state.imports) {
            const option = document.createElement("option");
            option.value = String(item.id);
            option.textContent = `${item.id} · ${item.positionName} · ${item.reportDate} · ${item.status}`;
            select.appendChild(option);
        }

        if (keepSelection && state.currentImportId && state.imports.some(x => x.id === state.currentImportId)) {
            select.value = String(state.currentImportId);
        } else {
            state.currentImportId = state.imports[0].id;
            select.value = String(state.currentImportId);
        }

        await loadDashboard(state.currentImportId);
    } catch (error) {
        renderEmptyState(`Не удалось загрузить импорты: ${error.message}`);
    }
}

async function loadDashboard(importId) {
    try {
        const [importInfo, summary, divisions] = await Promise.all([
            apiGet(`/api/imports/${importId}`),
            apiGet(`/api/analytics/summary?importId=${importId}`),
            apiGet(`/api/analytics/divisions?importId=${importId}&take=30`)
        ]);

        renderImportMeta(importInfo);
        renderKpi(summary);
        renderDivisionsTable(divisions.rows ?? []);
        renderStaffingBars(divisions.rows ?? []);
        await loadForecast(importId);
    } catch (error) {
        renderErrorState(error.message);
    }
}

async function loadForecast(importId) {
    renderForecastLoading();

    try {
        const horizonMonths = getIntValue("horizonInput", 6, 1, 24);
        const hirePercent = getIntValue("hirePercentInput", 100, 0, 500);
        const outflowPercent = getIntValue("outflowPercentInput", 100, 0, 500);
        const replenishmentPercent = getIntValue("replenishmentPercentInput", 100, 0, 500);

        const query = new URLSearchParams({
            importId: String(importId),
            horizonMonths: String(horizonMonths),
            hirePercent: String(hirePercent),
            outflowPercent: String(outflowPercent),
            replenishmentPercent: String(replenishmentPercent)
        });

        const data = await apiGet(`/api/forecast/run?${query.toString()}`);
        state.forecast = data;

        renderForecastKpi(data);
        renderForecastNote(data);
        renderForecastChart(data.monthlyTotals ?? []);
        renderForecastTable(data.monthlyTotals ?? []);
    } catch (error) {
        renderForecastError(error.message);
    }
}

function renderImportMeta(importInfo) {
    const host = document.getElementById("importMeta");

    host.innerHTML = `
        <div class="meta-item">
            <div class="meta-label">ID импорта</div>
            <div class="meta-value">${escapeHtml(String(importInfo.id ?? "—"))}</div>
        </div>
        <div class="meta-item">
            <div class="meta-label">Профессия</div>
            <div class="meta-value">${escapeHtml(importInfo.positionName ?? "—")}</div>
        </div>
        <div class="meta-item">
            <div class="meta-label">Дата отчёта</div>
            <div class="meta-value">${escapeHtml(importInfo.reportDate ?? "—")}</div>
        </div>
        <div class="meta-item">
            <div class="meta-label">Статус</div>
            <div class="meta-value">${escapeHtml(importInfo.status ?? "—")}</div>
        </div>
        <div class="meta-item">
            <div class="meta-label">Исходный файл</div>
            <div class="meta-value">${escapeHtml(importInfo.sourceFileName ?? "—")}</div>
        </div>
        <div class="meta-item">
            <div class="meta-label">Загружен</div>
            <div class="meta-value">${escapeHtml(formatDateTime(importInfo.uploadedAt))}</div>
        </div>
    `;
}

function renderKpi(summary) {
    const host = document.getElementById("kpiGrid");

    const cards = [
        { title: "Подразделений", value: formatNumber(summary.divisionsCount) },
        { title: "Всего метрик", value: formatNumber(summary.metricsCount) },
        { title: "Фактическая численность", value: formatNumber(summary.totalHeadcount) },
        { title: "Потребность", value: formatNumber(summary.totalNeed) },
        { title: "Дефицит", value: formatNumber(summary.totalDeficit) },
        { title: "Укомплектованность", value: formatPercent(summary.overallStaffingPct) }
    ];

    host.innerHTML = cards.map(card => `
        <div class="kpi">
            <div class="kpi-title">${escapeHtml(card.title)}</div>
            <div class="kpi-value">${escapeHtml(card.value)}</div>
        </div>
    `).join("");
}

function renderDivisionsTable(rows) {
    const host = document.getElementById("divisionsTableHost");

    if (!rows.length) {
        host.innerHTML = `<div class="empty">Нет данных по подразделениям для выбранного импорта.</div>`;
        return;
    }

    const body = rows.map(row => `
        <tr>
            <td>
                <div>${escapeHtml(row.divisionName ?? "—")}</div>
                <div class="small">Дата метрик: ${escapeHtml(row.latestMetricDate ?? "—")}</div>
            </td>
            <td>
                <div>${escapeHtml(formatNumber(row.headcount))}</div>
                <div class="small">${escapeHtml(row.headcountKey ?? "нет ключа")}</div>
            </td>
            <td>
                <div>${escapeHtml(formatNumber(row.need))}</div>
                <div class="small">${escapeHtml(row.needKey ?? "нет ключа")}</div>
            </td>
            <td>${escapeHtml(formatNumber(row.deficit))}</td>
            <td>${escapeHtml(formatPercent(row.staffingPct))}</td>
        </tr>
    `).join("");

    host.innerHTML = `
        <table>
            <thead>
                <tr>
                    <th>Подразделение</th>
                    <th>Численность</th>
                    <th>Потребность</th>
                    <th>Дефицит</th>
                    <th>Укомплектованность</th>
                </tr>
            </thead>
            <tbody>${body}</tbody>
        </table>
    `;
}

function renderStaffingBars(rows) {
    const host = document.getElementById("staffingBars");

    if (!rows.length) {
        host.innerHTML = `<div class="empty">Нет данных для визуализации.</div>`;
        return;
    }

    const weakest = [...rows]
        .sort((a, b) => (a.staffingPct ?? 9999) - (b.staffingPct ?? 9999))
        .slice(0, 12);

    host.innerHTML = weakest.map(row => {
        const pct = clamp(row.staffingPct ?? 0, 0, 100);

        return `
            <div class="bar-item">
                <div class="bar-label">${escapeHtml(row.divisionName ?? "—")}</div>
                <div class="bar-track">
                    <div class="bar-fill" style="width:${pct}%"></div>
                </div>
                <div><strong>${escapeHtml(formatPercent(row.staffingPct))}</strong></div>
            </div>
        `;
    }).join("");
}

function renderForecastKpi(data) {
    const host = document.getElementById("forecastKpiGrid");
    const totals = data.monthlyTotals ?? [];

    if (!totals.length) {
        host.innerHTML = `<div class="empty">Для выбранного импорта прогнозные показатели не построены.</div>`;
        return;
    }

    const last = totals[totals.length - 1];

    const cards = [
        { title: "Горизонт прогноза", value: `${data.horizonMonths} мес.` },
        { title: "Рядов обработано", value: formatNumber(data.seriesProcessed) },
        { title: "Численность на конец периода", value: formatNumber(last.headcountTotal) },
        { title: "Потребность на конец периода", value: formatNumber(last.staffTotal) },
        { title: "Укомплектованность на конец периода", value: formatPercent(last.staffingPct) },
        { title: "Найм / отток", value: `${formatNumber(last.hireTotal)} / ${formatNumber(last.outflowTotal)}` }
    ];

    host.innerHTML = cards.map(card => `
        <div class="kpi">
            <div class="kpi-title">${escapeHtml(card.title)}</div>
            <div class="kpi-value">${escapeHtml(card.value)}</div>
        </div>
    `).join("");
}

function renderForecastNote(data) {
    const host = document.getElementById("forecastNote");
    const warningsCount = Number(data.warningsCount ?? 0);
    const firstWarning = (data.warnings && data.warnings.length > 0)
        ? data.warnings[0]
        : null;

    if (warningsCount === 0) {
        host.textContent = "Прогноз построен без критических ошибок. Сценарные коэффициенты применены к текущему импорту.";
        return;
    }

    host.textContent = `Прогноз построен с предупреждениями (${warningsCount}). Пример: ${firstWarning}`;
}

function renderForecastChart(totals) {
    const host = document.getElementById("forecastChartHost");

    if (!totals.length) {
        host.innerHTML = `<div class="empty">Нет данных для графика прогноза.</div>`;
        return;
    }

    const width = 920;
    const height = 340;
    const padLeft = 60;
    const padRight = 20;
    const padTop = 18;
    const padBottom = 46;

    const plotWidth = width - padLeft - padRight;
    const plotHeight = height - padTop - padBottom;

    const maxY = Math.max(
        1,
        ...totals.flatMap(x => [
            Number(x.headcountTotal ?? 0),
            Number(x.staffTotal ?? 0)
        ])
    );

    const getX = (index) => {
        if (totals.length === 1) return padLeft + plotWidth / 2;
        return padLeft + (plotWidth * index) / (totals.length - 1);
    };

    const getY = (value) => {
        const numeric = Number(value ?? 0);
        return padTop + plotHeight - (numeric / maxY) * plotHeight;
    };

    const buildPolyline = (selector) =>
        totals.map((row, index) => `${getX(index)},${getY(selector(row))}`).join(" ");

    const buildCircles = (selector, color) =>
        totals.map((row, index) => `
            <circle cx="${getX(index)}" cy="${getY(selector(row))}" r="4" fill="${color}"></circle>
        `).join("");

    const gridLines = [];
    const steps = 4;

    for (let i = 0; i <= steps; i++) {
        const y = padTop + (plotHeight * i) / steps;
        const labelValue = maxY - (maxY * i) / steps;

        gridLines.push(`
            <line x1="${padLeft}" y1="${y}" x2="${width - padRight}" y2="${y}" stroke="#e5e7eb" stroke-width="1" />
        `);

        gridLines.push(`
            <text x="${padLeft - 10}" y="${y + 4}" text-anchor="end" font-size="12" fill="#6b7280">
                ${escapeHtml(formatNumber(labelValue))}
            </text>
        `);
    }

    const xLabels = totals.map((row, index) => `
        <text x="${getX(index)}" y="${height - 14}" text-anchor="middle" font-size="12" fill="#6b7280">
            ${escapeHtml(formatMonth(row.forecastDate))}
        </text>
    `).join("");

    const staffPolyline = buildPolyline(row => row.staffTotal);
    const headcountPolyline = buildPolyline(row => row.headcountTotal);

    host.innerHTML = `
        <svg viewBox="0 0 ${width} ${height}" width="100%" height="320" aria-label="Forecast chart">
            ${gridLines.join("")}

            <polyline fill="none" stroke="#1d4ed8" stroke-width="3" points="${staffPolyline}"></polyline>
            <polyline fill="none" stroke="#16a34a" stroke-width="3" points="${headcountPolyline}"></polyline>

            ${buildCircles(row => row.staffTotal, "#1d4ed8")}
            ${buildCircles(row => row.headcountTotal, "#16a34a")}
            ${xLabels}
        </svg>
    `;
}

function renderForecastTable(totals) {
    const host = document.getElementById("forecastTableHost");

    if (!totals.length) {
        host.innerHTML = `<div class="empty">Нет данных для таблицы прогноза.</div>`;
        return;
    }

    const body = totals.map(row => `
        <tr>
            <td>${escapeHtml(formatMonth(row.forecastDate))}</td>
            <td>${escapeHtml(formatNumber(row.staffTotal))}</td>
            <td>${escapeHtml(formatNumber(row.headcountTotal))}</td>
            <td>${escapeHtml(formatNumber(row.hireTotal))}</td>
            <td>${escapeHtml(formatNumber(row.outflowTotal))}</td>
            <td>${escapeHtml(formatNumber(row.replenishmentTotal))}</td>
            <td>${escapeHtml(formatPercent(row.staffingPct))}</td>
        </tr>
    `).join("");

    host.innerHTML = `
        <table>
            <thead>
                <tr>
                    <th>Месяц</th>
                    <th>Потребность / штатная база</th>
                    <th>Численность</th>
                    <th>Найм</th>
                    <th>Отток</th>
                    <th>Восполнение</th>
                    <th>Укомплектованность</th>
                </tr>
            </thead>
            <tbody>${body}</tbody>
        </table>
    `;
}

function renderForecastLoading() {
    document.getElementById("forecastKpiGrid").innerHTML = `<div class="empty">Идёт расчёт прогноза...</div>`;
    document.getElementById("forecastNote").textContent = "Подготовка прогнозных данных...";
    document.getElementById("forecastChartHost").innerHTML = `<div class="empty">Строим график...</div>`;
    document.getElementById("forecastTableHost").innerHTML = `<div class="empty">Формируем таблицу прогноза...</div>`;
}

function renderForecastError(message) {
    document.getElementById("forecastKpiGrid").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("forecastNote").textContent = escapeHtml(message);
    document.getElementById("forecastChartHost").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("forecastTableHost").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
}

function renderEmptyState(message) {
    document.getElementById("importMeta").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("kpiGrid").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("divisionsTableHost").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("staffingBars").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("forecastKpiGrid").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("forecastNote").textContent = message;
    document.getElementById("forecastChartHost").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
    document.getElementById("forecastTableHost").innerHTML = `<div class="empty">${escapeHtml(message)}</div>`;
}

function renderErrorState(message) {
    renderEmptyState(message);
}

function getIntValue(id, defaultValue, min, max) {
    const element = document.getElementById(id);
    const parsed = Number(element?.value);

    if (!Number.isFinite(parsed)) return defaultValue;

    return Math.max(min, Math.min(max, Math.round(parsed)));
}

function formatNumber(value) {
    if (value === null || value === undefined) return "—";
    return numberFormatter.format(value);
}

function formatPercent(value) {
    if (value === null || value === undefined) return "—";
    return `${numberFormatter.format(value)}%`;
}

function formatDateTime(value) {
    if (!value) return "—";

    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return String(value);

    return date.toLocaleString("ru-RU");
}

function formatMonth(value) {
    if (!value) return "—";

    const parts = String(value).split("-");
    if (parts.length >= 2) {
        return `${parts[1]}.${parts[0]}`;
    }

    return String(value);
}

function clamp(value, min, max) {
    return Math.max(min, Math.min(max, value));
}

function escapeHtml(value) {
    return String(value)
        .replaceAll("&", "&amp;")
        .replaceAll("<", "&lt;")
        .replaceAll(">", "&gt;")
        .replaceAll('"', "&quot;")
        .replaceAll("'", "&#039;");
}