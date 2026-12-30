const MATH_JAX_SCRIPT_ID = 'chat-mathjax'

// MathJax finds its fonts next to this script, so the folder keeps the layout in which MathJax is published.
const MATH_JAX_SCRIPT_SRC = 'mathjax/tex-mml-chtml.js'

// A formula of its own, see MathJaxBlock.razor, and one within a text, see MathJaxInline.razor:
const BLOCK_SELECTOR = '.chat-mathjax-block'
const INLINE_SELECTOR = '.chat-mathjax-inline'

const INTERSECTION_ROOT_MARGIN = '240px 0px 240px 0px'

// A batch has to fit into a frame of the window. It takes four formulas of their own, or six times as many of the small ones within
// a text, which take about as long.
const MAX_COST_PER_BATCH = 24
const COST_PER_BLOCK = 6

const containerStates = new Map()
const pendingMathElements = new Set()

let mathJaxReadyPromise = null
let batchScheduled = false
let typesetInProgress = false

// The attributes through which a formula could load something, lead somewhere, run code, or style more than itself. MathJax puts the
// values of the four font attributes into a style as they are, so what follows a semicolon there becomes a style of its own.
const FORBIDDEN_MATH_ATTRIBUTES = ['href', 'src', 'altimg', 'style', 'background', 'class', 'id', 'fontfamily', 'fontsize', 'fontweight', 'fontstyle']

// A formula comes from a model, which a prompt injection may steer. TeX itself loads nothing, but \mmlToken lets a formula set
// the attributes of its MathML elements: an image or a style with an address would load it without a click, and a link could run
// code in this window. This filter runs on every formula after MathJax read it and before MathJax writes any HTML.
function removeForbiddenAttributes({ data }) {
    const root = data.root ?? data
    root.walkTree(node => {
        const attributes = node.attributes?.getAllAttributes()
        if (!attributes)
            return

        for (const name of FORBIDDEN_MATH_ATTRIBUTES)
            delete attributes[name]
    })
}

// The extensions of MathJax which come with AI Studio, such as mhchem for chemical formulas. MathJax loads all of them with its
// start and shows no formula at all when the file of one is missing. Never add html, whose \href, \style, \class, and \cssId let a
// formula reach beyond itself, nor action, whose formulas react to clicks.
const MATH_JAX_EXTENSIONS = ['amscd', 'boldsymbol', 'braket', 'cancel', 'color', 'enclose', 'extpfeil', 'gensymb', 'mathtools', 'mhchem', 'unicode']

// The commands which scientific papers and Wikipedia use although MathJax does not know them, each with what it stands for. They
// reach an answer when a model quotes a formula of a web page. An export has a list of its own, PandocFormulaRules.SUBSTITUTES.
// \footnotesize and \NVar, with which the DLMF marks its variables, change nothing about what a formula says.
const MATH_JAX_SUBSTITUTES = {
    and: '\\land',
    bm: '\\boldsymbol',
    C: '\\mathbb{C}',
    Complex: '\\mathbb{C}',
    footnotesize: '',
    mathbbm: '\\mathbb',
    mathds: '\\mathbb',
    N: '\\mathbb{N}',
    NVar: '',
    Q: '\\mathbb{Q}',
    R: '\\mathbb{R}',
    sgn: '\\operatorname{sgn}',
    Z: '\\mathbb{Z}'
}

// MathJax takes over this object when it loads, so it has to be in place before anything loads the script. The packages autoload
// and require fetch extensions which do not come with AI Studio: one such command would fail its formula and the ones next to it.
// Without them, MathJax shows only the unknown command in red.
window.MathJax = {
    options: { enableMenu: false },
    loader: { load: MATH_JAX_EXTENSIONS.map(name => `[tex]/${name}`) },
    tex: { macros: MATH_JAX_SUBSTITUTES, packages: { '[+]': MATH_JAX_EXTENSIONS, '[-]': ['autoload', 'require'] } },
    startup: {
        typeset: false,
        ready: () => {
            window.MathJax.startup.defaultReady()
            for (const input of window.MathJax.startup.input)
                input.postFilters.add(removeForbiddenAttributes)
        }
    }
}

function isMathJaxReady() {
    return typeof window.MathJax?.typesetPromise === 'function' || typeof window.MathJax?.typeset === 'function'
}

function waitForMathJaxReady(attempt = 0) {
    if (isMathJaxReady())
        return Promise.resolve()

    if (attempt >= 80)
        return Promise.reject(new Error('MathJax did not finish loading in time.'))

    return new Promise((resolve, reject) => {
        window.setTimeout(() => {
            waitForMathJaxReady(attempt + 1).then(resolve).catch(reject)
        }, 50)
    })
}

function ensureMathJaxLoaded() {
    if (isMathJaxReady())
        return Promise.resolve()

    if (mathJaxReadyPromise)
        return mathJaxReadyPromise

    mathJaxReadyPromise = new Promise((resolve, reject) => {
        let script = document.getElementById(MATH_JAX_SCRIPT_ID)

        const onLoad = () => {
            waitForMathJaxReady().then(resolve).catch(reject)
        }

        const onError = () => reject(new Error('Failed to load the MathJax script.'))

        if (!script) {
            script = document.createElement('script')
            script.id = MATH_JAX_SCRIPT_ID
            script.type = 'text/javascript'
            script.src = MATH_JAX_SCRIPT_SRC
            script.addEventListener('load', onLoad, { once: true })
            script.addEventListener('error', onError, { once: true })
            document.head.appendChild(script)
            return
        }

        script.addEventListener('load', onLoad, { once: true })
        script.addEventListener('error', onError, { once: true })
        void waitForMathJaxReady().then(resolve).catch(() => {})
    }).catch(error => {
        mathJaxReadyPromise = null
        throw error
    })

    return mathJaxReadyPromise
}

function createContainerState() {
    return {
        signature: '',
        observer: null,
        observedElements: new Set()
    }
}

function disconnectContainerState(state) {
    if (state.observer) {
        state.observer.disconnect()
        state.observer = null
    }

    for (const element of state.observedElements)
        pendingMathElements.delete(element)

    state.observedElements.clear()
}

function isNearViewport(element) {
    const rect = element.getBoundingClientRect()
    return rect.bottom >= -240 && rect.top <= window.innerHeight + 240
}

function queueElementForTypeset(element, signature) {
    if (!element || !element.isConnected)
        return

    if (element.dataset.chatMathProcessedSignature === signature)
        return

    element.dataset.chatMathTargetSignature = signature
    element.dataset.chatMathPending = 'true'
    pendingMathElements.add(element)
    schedulePendingTypeset(false)
}

function schedulePendingTypeset(useIdleCallback) {
    if (batchScheduled)
        return

    batchScheduled = true
    const flush = () => {
        batchScheduled = false
        void flushPendingTypeset()
    }

    if (useIdleCallback && typeof window.requestIdleCallback === 'function') {
        window.requestIdleCallback(flush, { timeout: 120 })
        return
    }

    window.requestAnimationFrame(flush)
}

async function flushPendingTypeset() {
    if (typesetInProgress || pendingMathElements.size === 0)
        return

    typesetInProgress = true
    const elementsToTypeset = []
    let cost = 0

    try {
        await ensureMathJaxLoaded()

        for (const element of pendingMathElements) {
            if (cost >= MAX_COST_PER_BATCH)
                break

            if (!element.isConnected) {
                pendingMathElements.delete(element)
                continue
            }

            const targetSignature = element.dataset.chatMathTargetSignature ?? ''
            if (element.dataset.chatMathProcessedSignature === targetSignature) {
                pendingMathElements.delete(element)
                element.dataset.chatMathPending = 'false'
                continue
            }

            elementsToTypeset.push(element)
            cost += element.matches(BLOCK_SELECTOR) ? COST_PER_BLOCK : 1
        }

        if (elementsToTypeset.length === 0)
            return

        for (const element of elementsToTypeset)
            pendingMathElements.delete(element)

        if (typeof window.MathJax?.typesetClear === 'function') {
            try {
                window.MathJax.typesetClear(elementsToTypeset)
            } catch (error) {
                console.warn('chatMath: failed to clear previous MathJax state.', error)
            }
        }

        if (typeof window.MathJax?.typesetPromise === 'function')
            await window.MathJax.typesetPromise(elementsToTypeset)
        else if (typeof window.MathJax?.typeset === 'function')
            window.MathJax.typeset(elementsToTypeset)

        for (const element of elementsToTypeset) {
            element.dataset.chatMathProcessedSignature = element.dataset.chatMathTargetSignature ?? ''
            element.dataset.chatMathPending = 'false'
        }
    } catch (error) {
        console.warn('chatMath: failed to typeset math content.', error)

        for (const element of elementsToTypeset)
            if (element.isConnected)
                pendingMathElements.add(element)
    } finally {
        typesetInProgress = false

        if (pendingMathElements.size > 0)
            schedulePendingTypeset(true)
    }
}

function createIntersectionObserver(state, signature) {
    return new IntersectionObserver(entries => {
        let queuedVisibleElement = false

        for (const entry of entries) {
            if (!entry.isIntersecting)
                continue

            const element = entry.target
            state.observer?.unobserve(element)
            state.observedElements.delete(element)
            queueElementForTypeset(element, signature)
            queuedVisibleElement = true
        }

        if (queuedVisibleElement)
            schedulePendingTypeset(true)
    }, {
        root: null,
        rootMargin: INTERSECTION_ROOT_MARGIN,
        threshold: 0.01
    })
}

function getMathElements(container) {
    return Array.from(container.querySelectorAll(`${BLOCK_SELECTOR}, ${INLINE_SELECTOR}`))
}

// Blazor gives another formula a new element, so an element with a formula of MathJax in it is done. MathJax would find the formula
// in it once more, in the hidden copy it makes for screen readers, and typeset it there.
function isTypeset(element) {
    return element.querySelector('mjx-container') !== null
}

window.chatMath = {
    syncContainer: async function(container, signature) {
        if (!container)
            return

        let state = containerStates.get(container)
        if (!state) {
            state = createContainerState()
            containerStates.set(container, state)
        }

        if (state.signature === signature)
            return

        disconnectContainerState(state)
        state.signature = signature

        const mathElements = getMathElements(container).filter(element => !isTypeset(element))
        if (mathElements.length === 0)
            return

        await ensureMathJaxLoaded()

        state.observer = createIntersectionObserver(state, signature)

        for (const element of mathElements) {
            if (isNearViewport(element)) {
                queueElementForTypeset(element, signature)
                continue
            }

            element.dataset.chatMathTargetSignature = signature
            state.observer.observe(element)
            state.observedElements.add(element)
        }

        schedulePendingTypeset(false)
    },

    disposeContainer: function(container) {
        if (!container)
            return

        const state = containerStates.get(container)
        if (!state)
            return

        disconnectContainerState(state)
        containerStates.delete(container)

        const mathElements = getMathElements(container)
        for (const element of mathElements)
            pendingMathElements.delete(element)

        if (typeof window.MathJax?.typesetClear === 'function' && mathElements.length > 0) {
            try {
                window.MathJax.typesetClear(mathElements)
            } catch (error) {
                console.warn('chatMath: failed to clear container MathJax state during dispose.', error)
            }
        }
    }
}