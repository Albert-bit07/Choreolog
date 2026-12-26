FROM ubuntu:24.04 AS build
RUN apt-get update && DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends \
    build-essential ca-certificates cmake curl git ninja-build pkg-config python3 tar unzip zip autoconf automake libtool libgrpc++-dev protobuf-compiler-grpc protobuf-compiler libprotobuf-dev
WORKDIR /src
COPY vcpkg.json .
RUN git init /opt/vcpkg && git -C /opt/vcpkg remote add origin https://github.com/microsoft/vcpkg.git && \
    git -C /opt/vcpkg fetch --depth 1 origin "$(python3 -c 'import json;print(json.load(open("vcpkg.json"))["builtin-baseline"])')" && \
    git -C /opt/vcpkg checkout FETCH_HEAD && /opt/vcpkg/bootstrap-vcpkg.sh -disableMetrics
ENV VCPKG_MAX_CONCURRENCY=2
RUN /opt/vcpkg/vcpkg install
COPY CMakeLists.txt .
COPY cmake cmake
COPY cpp-runtime cpp-runtime
COPY proto proto
RUN cmake -S . -B out -G Ninja -DCMAKE_BUILD_TYPE=Release \
    -DCMAKE_TOOLCHAIN_FILE=/opt/vcpkg/scripts/buildsystems/vcpkg.cmake \
    -DVCPKG_INSTALLED_DIR=/src/vcpkg_installed \
    -DCHOREOOS_BUILD_TESTS=OFF -DCHOREOOS_BUILD_BENCHMARKS=OFF -DCHOREOOS_BUILD_MANAGEMENT_API=ON && \
    cmake --build out --parallel 2 --target choreoos-node choreoos-cli choreoos-management

FROM ubuntu:24.04 AS runtime
RUN apt-get update && apt-get install -y --no-install-recommends libgrpc++-dev libprotobuf-dev && rm -rf /var/lib/apt/lists/*
RUN mkdir /data && chown 1000:1000 /data
COPY --from=build /src/out/cpp-runtime/choreoos-* /usr/local/bin/
RUN choreoos-management 2>&1 | grep -qi usage
COPY deploy/*.conf /etc/choreo/
USER 1000:1000
CMD ["choreoos-node", "/etc/choreo/1.conf"]

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS publish
WORKDIR /src
COPY proto proto
COPY dotnet-dashboard dotnet-dashboard
RUN dotnet publish dotnet-dashboard/src/ChoreoOS.TemporalWorker -c Release -o /worker

FROM mcr.microsoft.com/dotnet/runtime:8.0 AS worker
WORKDIR /app
COPY --from=publish /worker .
USER app
ENTRYPOINT ["dotnet","ChoreoOS.TemporalWorker.dll"]
