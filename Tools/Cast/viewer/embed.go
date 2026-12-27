package viewer

import "embed"

//go:embed *.html *.js *.css
var Files embed.FS

// Keep the approved HTML and the existing /app.js URL. Bundle once per process.
var App = func() []byte {
	pacer, err := Files.ReadFile("playout.js")
	if err != nil {
		panic(err)
	}
	app, err := Files.ReadFile("app.js")
	if err != nil {
		panic(err)
	}
	return append(append(pacer, '\n'), app...)
}()
