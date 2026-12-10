# Build context: the repository root.

FROM golang:1.27 AS build
WORKDIR /src/simulator
COPY contract/ /src/contract/
COPY simulator/go.mod simulator/go.sum ./
RUN go mod download
COPY simulator/ ./
RUN CGO_ENABLED=0 go build -o /simulator ./cmd/simulator

FROM gcr.io/distroless/static-debian12
COPY --from=build /simulator /simulator
COPY simulator/homes/ /homes/
ENV SIM_HOME=/homes/default.yaml
ENTRYPOINT ["/simulator"]
