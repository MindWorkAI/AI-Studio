// Draws the charts of chat answers with ECharts, see ChatChartBlock.
//
// ECharts comes with the app once, for the Visual Briefing. The window loads that copy from the app
// server only when it shows its first chart, see ChatChartScriptEndpoint. Every chart keeps one
// ECharts instance, which follows the size of its element and goes away with it.

const ECHARTS_SCRIPT_ID = 'chat-chart-echarts'
const ECHARTS_SCRIPT_SRC = 'chat-chart/echarts.js'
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

function disposeState(element) {
    const state = chartStates.get(element)
    if (!state)
        return

    state.observer.disconnect()
    state.chart.dispose()
    chartStates.delete(element)
}

window.chatChart = {
    // Draws the chart with the option as JSON, or updates the one drawn before:
    render(element, optionJson) {
        if (!element)
            return

        const option = JSON.parse(optionJson)
        ensureEChartsLoaded().then(() => {
            if (!element.isConnected) {
                disposeState(element)
                return
            }

            let state = chartStates.get(element)
            if (!state) {
                // SVG keeps lines and text sharp at every zoom level of the window:
                const chart = window.echarts.init(element, null, { renderer: 'svg' })
                const observer = new ResizeObserver(() => chart.resize())
                observer.observe(element)
                state = { chart, observer }
                chartStates.set(element, state)
            }

            state.chart.setOption(option, true)
        }).catch(error => console.error('Chat chart: ' + error.message))
    },

    dispose(element) {
        if (element)
            disposeState(element)
    }
}