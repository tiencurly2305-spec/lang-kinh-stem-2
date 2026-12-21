package viewer

import "embed"

//go:embed *.html *.js *.css
var Files embed.FS
