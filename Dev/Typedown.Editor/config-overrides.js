/*eslint-disable*/
var path = require("path")
var webpack = require("webpack")

const paths = require('react-scripts/config/paths')
paths.appBuild = path.join(path.dirname(paths.appBuild),'../Typedown/Resources/Statics')

module.exports = function override(config, env) {
    const overrideConfig = {
        ...config,
        module: {
            ...config.module,
            rules: [
                ...config.module.rules,
                {
                    test: require.resolve(path.join(__dirname, './src/assets/libs/snap.svg-min.js')),
                    use: 'imports-loader?this=>window,fix=>module.exports=0'
                }
            ]
        },
        resolve: {
            ...config.resolve,
            alias: {
                ...config.resolve.alias,
                snapsvg: path.join(__dirname, './src/assets/libs/snap.svg-min.js')
            },
        },
        // No LimitChunkCountPlugin({ maxChunks: 1 }) any more: it put every import() into main.js - all of Prism's
        // languages, Vega, flowchart.js and the sequence diagrams, 4.0 MB parsed at every start for what most documents
        // never draw (the audit's P9, 2026-12-23). It was there for webpack's Mermaid under file://; Mermaid is its own
        // script (lazy-mermaid.js) and the page is https://editor.invalid/ now, where script-src 'self' takes the chunks.
        plugins: [
            ...config.plugins,
            new webpack.ProvidePlugin({
                process: 'process/browser.js',
            }),
        ]
    }

    return overrideConfig;
}
