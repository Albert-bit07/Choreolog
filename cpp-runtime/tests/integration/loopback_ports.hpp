#pragma once

#include <array>
#include <boost/asio.hpp>
#include <cstddef>
#include <cstdint>
#include <vector>

namespace choreoos::network {

// Hold every ephemeral port until the complete set is distinct. The servers
// bind immediately afterwards. Another process can still race that bind.
template <std::size_t Count>
std::array<std::uint16_t, Count> loopback_ports() {
  using boost::asio::ip::tcp;
  boost::asio::io_context io;
  std::vector<tcp::acceptor> held;
  std::array<std::uint16_t, Count> result{};
  for (auto& port : result) {
    held.emplace_back(io, tcp::endpoint{boost::asio::ip::make_address("127.0.0.1"), 0});
    port = held.back().local_endpoint().port();
  }
  return result;
}

}  // namespace choreoos::network
