module github.com/francisco3ferraz/homestat/simulator

go 1.27.4

require (
	github.com/eclipse/paho.mqtt.golang v1.5.2
	github.com/francisco3ferraz/homestat/contract v0.0.0
	github.com/mochi-mqtt/server/v2 v2.7.9
	gopkg.in/yaml.v3 v3.0.1
)

require (
	github.com/gorilla/websocket v1.5.3 // indirect
	github.com/rs/xid v1.4.0 // indirect
	github.com/santhosh-tekuri/jsonschema/v6 v6.0.3 // indirect
	golang.org/x/net v0.55.0 // indirect
	golang.org/x/sync v0.20.0 // indirect
	golang.org/x/text v0.37.0 // indirect
)

replace github.com/francisco3ferraz/homestat/contract => ../contract
