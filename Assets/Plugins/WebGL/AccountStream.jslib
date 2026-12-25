mergeInto(LibraryManager.library, {
  $AVStreams: { next: 1, sockets: {} },
  AVStreamOpen__deps: ['$AVStreams'],
  AVStreamOpen: function(url, ticket) {
    var id = AVStreams.next++;
    try {
      var socket = new WebSocket(UTF8ToString(url), ['av1', UTF8ToString(ticket)]);
      AVStreams.sockets[id] = socket;
      socket.onmessage = function(e) {
        if (socket.protocol === 'av1' && typeof e.data === 'string' && e.data.length < 512)
          socket.pending = e.data;
      };
      socket.onclose = function(e) {
        socket.pending = e.code === 4001 ? (e.reason === 'deactivated' ? 'deactivated' : 'revoked') : 'closed';
      };
      return id;
    } catch (err) { return 0; }
  },
  AVStreamRead__deps: ['$AVStreams'],
  AVStreamRead: function(id) {
    var socket = AVStreams.sockets[id];
    if (!socket || !socket.pending) return 0;
    var message = socket.pending;
    socket.pending = null;
    return stringToNewUTF8(message);
  },
  AVStreamAck__deps: ['$AVStreams'],
  AVStreamAck: function(id, value) {
    var socket = AVStreams.sockets[id];
    if (socket && socket.readyState === 1) socket.send(UTF8ToString(value));
  },
  AVStreamClose__deps: ['$AVStreams'],
  AVStreamClose: function(id) {
    var socket = AVStreams.sockets[id];
    delete AVStreams.sockets[id];
    if (socket) socket.close();
  }
});
