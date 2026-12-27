// Draws the charts of chat answers with ECharts, see ChatChartPlot.
//
// The window loads ECharts only when it shows its first chart. The Visual Briefing embeds the same copy
// into its exports. Every chart keeps one ECharts instance, which follows the size of its element and
// goes away with it.

const ECHARTS_SCRIPT_ID = 'chat-chart-echarts'
const ECHARTS_SCRIPT_SRC = 'echarts/echarts.min.js'
const chartStates = new Map()

let echartsReadyPromise = null

function ensureEChartsLoaded() {
    if (window.echarts)
        return Promise.resolve()

    if (echartsReadyPromise)
        return echartsReadyPromise

    echartsReadyPromise = new Promise((resolve, reject) => {
        //
        // ECharts registers itself as an AMD module instead of window.echarts whenever an AMD loader is
        // present, e.g., the one of a code editor. It is hidden while the script runs:
        //
        const amdDefine = window.define
        window.define = undefined
        const restoreDefine = () => { window.define = amdDefine }

        const script = document.createElement('script')
        script.id = ECHARTS_SCRIPT_ID
        script.type = 'text/javascript'
        script.src = ECHARTS_SCRIPT_SRC
        script.addEventListener('load', () => {
            restoreDefine()
            window.echarts ? resolve() : reject(new Error('ECharts did not define itself.'))
        }, { once: true })

        script.addEventListener('error', () => {
            restoreDefine()
            reject(new Error('Failed to load the ECharts script.'))
        }, { once: true })

        document.head.appendChild(script)
    }).catch(error => {
        // A later chart may try again, e.g., after the connection came back:
        echartsReadyPromise = null
        document.getElementById(ECHARTS_SCRIPT_ID)?.remove()
        throw error
    })

    return echartsReadyPromise
}

// Writes numbers by the same rules as ChatChartNumberFormat.cs, keep both in step:
function createNumberWriter(culture) {
    const formats = new Map()
    const formatFor = (key, options) => {
        if (!formats.has(key))
            formats.set(key, new Intl.NumberFormat(culture, options))

        return formats.get(key)
    }

    return value => {
        const magnitude = Math.abs(value)
        if ((magnitude > 0 && magnitude < 1e-6) || magnitude >= 1e15)
            return formatFor('exponent', { notation: 'scientific', maximumFractionDigits: 5 }).format(value)

        const exponent = magnitude > 0 ? Math.floor(Math.log10(magnitude)) : 0
        const maximumFractionDigits = Math.max(2, 5 - exponent)
        const useGrouping = magnitude >= 10000
        return formatFor(`${maximumFractionDigits}|${useGrouping}`, { maximumFractionDigits, useGrouping }).format(value)
    }
}

// Writes the time of a tooltip, without the time of day when the whole chart shows dates:
function createTimeWriter(culture, series) {
    const timesOf = ({ data }) => data.map(item => Date.parse((item.value ?? item)[0]))
    const areDates = series.flatMap(timesOf).every(time => time % 86400000 === 0)
    const format = new Intl.DateTimeFormat(culture, { dateStyle: 'medium', timeStyle: areDates ? undefined : 'short', timeZone: 'UTC' })
    return value => format.format(value)
}

// Teaches ECharts the names of the months and days, which it needs for a time axis:
function registerLocale(culture) {
    const names = (dates, options) => {
        const format = new Intl.DateTimeFormat(culture, { ...options, timeZone: 'UTC' })
        return dates.map(date => format.format(date))
    }

    // The 7th of January 2024 was a Sunday, with which ECharts begins the week:
    const months = Array.from({ length: 12 }, (_, month) => Date.UTC(2024, month, 1))
    const days = Array.from({ length: 7 }, (_, day) => Date.UTC(2024, 0, 7 + day))
    window.echarts.registerLocale(culture, {
        time: {
            month: names(months, { month: 'long' }),
            monthAbbr: names(months, { month: 'short' }),
            dayOfWeek: names(days, { weekday: 'long' }),
            dayOfWeekAbbr: names(days, { weekday: 'short' })
        }
    })
}

// Adds what JSON cannot carry: the functions which write numbers and times in the language of the app.
function localize(option, culture) {
    const writeNumber = createNumberWriter(culture)
    for (const axis of [option.xAxis, option.yAxis])
        if (axis?.type === 'value')
            axis.axisLabel = { ...axis.axisLabel, formatter: writeNumber }

    //
    // The names in the tooltip come from the model. ECharts escapes them in the tooltip it builds itself, so
    // the tooltip never gets a formatter of its own, only one for its values and one for its heading:
    //
    option.tooltip.valueFormatter = value => Array.isArray(value) ? value.map(writeNumber).join(' · ') : writeNumber(value)
    const pointer = option.tooltip.axisPointer
    if (pointer && option.xAxis.type !== 'category') {
        const writeHeading = option.xAxis.type === 'time' ? createTimeWriter(culture, option.series) : writeNumber
        pointer.label = { formatter: ({ value }) => writeHeading(value) }
    }

    return option
}

function disposeState(element) {
    const state = chartStates.get(element)
    if (!state)
        return

    state.observer.disconnect()
    state.chart.dispose()
    chartStates.delete(element)
}

// Disposes the charts whose elements left the page before Blazor could name them:
function disposeRemovedCharts() {
    for (const element of [...chartStates.keys()])
        if (!element.isConnected)
            disposeState(element)
}

window.chatChart = {
    // Draws the chart with the option as JSON, or updates the one drawn before. The culture is the one of the
    // language of the app, e.g., de-DE:
    render(element, optionJson, cultureName) {
        if (!element)
            return

        const culture = cultureName || 'en-US'
        const option = localize(JSON.parse(optionJson), culture)
        ensureEChartsLoaded().then(() => {
            disposeRemovedCharts()
            if (!element.isConnected)
                return

            // ECharts takes the language only when it starts:
            if (chartStates.has(element) && chartStates.get(element).culture !== culture)
                disposeState(element)

            let state = chartStates.get(element)
            if (!state) {
                registerLocale(culture)

                // SVG keeps lines and text sharp at every zoom level of the window:
                const chart = window.echarts.init(element, null, { renderer: 'svg', locale: culture })
                const observer = new ResizeObserver(() => chart.resize())
                observer.observe(element)
                state = { chart, observer, culture }
                chartStates.set(element, state)
            }

            state.chart.setOption(option, true)
        }).catch(error => console.error('Chat chart: ' + error.message))
    },

    dispose(element) {
        if (element)
            disposeState(element)

        disposeRemovedCharts()
    }
}