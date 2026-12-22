// A local stand-in for both model APIs: it plays a fixed list of tool calls and keeps each request, so a real Claude Code or Codex can be
// checked without a model or a cost. Claude Code calls: ["Read", {...}]. Codex calls: JavaScript for its exec tool, as a string.
const http = require('http');
module.exports = (calls = []) => new Promise(ready => {
  const requests = [];
  const server = http.createServer((q, r) => { let body = ''; q.on('data', d => body += d).on('end', () => {
    const claude = /\/v1\/messages(\?|$)/.test(q.url), codex = /\/v1\/responses(\?|$)/.test(q.url);
    if (!claude && !codex) { r.writeHead(/count_tokens/.test(q.url) ? 200 : 404, { 'content-type': 'application/json' }); return r.end('{"input_tokens":1}'); }
    let j = {}; try { j = JSON.parse(body); } catch { }
    const main = codex || (j.tools || []).length > 0, call = main ? calls[requests.length] : null, id = 'call_' + requests.length;
    if (main) requests.push(body);
    const send = (type, data) => r.write(`event: ${type}\ndata: ${JSON.stringify({ type, ...data })}\n\n`);
    r.writeHead(200, { 'content-type': 'text/event-stream' });
    if (codex) {
      const usage = { input_tokens: 1000, input_tokens_details: { cached_tokens: 900 }, output_tokens: 10, output_tokens_details: { reasoning_tokens: 0 }, total_tokens: 1010 };
      const item = call ? { type: 'custom_tool_call', id: 'ctc_' + id, call_id: id, name: 'exec', input: call } : { type: 'message', id: 'msg_1', role: 'assistant', content: [{ type: 'output_text', text: 'ok', annotations: [] }] };
      send('response.created', { response: { id: 'resp_' + id } }); send('response.output_item.done', { output_index: 0, item });
      send('response.completed', { response: { id: 'resp_' + id, usage, output: [item] } });
    } else {
      const block = call ? { type: 'tool_use', id: 'toolu_' + id, name: call[0], input: {} } : { type: 'text', text: '' };
      send('message_start', { message: { id: 'msg_' + id, type: 'message', role: 'assistant', model: j.model, content: [], stop_reason: null, stop_sequence: null, usage: { input_tokens: 1, output_tokens: 1 } } });
      send('content_block_start', { index: 0, content_block: block });
      send('content_block_delta', { index: 0, delta: call ? { type: 'input_json_delta', partial_json: JSON.stringify(call[1]) } : { type: 'text_delta', text: 'ok' } });
      send('content_block_stop', { index: 0 }); send('message_delta', { delta: { stop_reason: call ? 'tool_use' : 'end_turn', stop_sequence: null }, usage: { output_tokens: 1 } }); send('message_stop', {});
    }
    r.end();
  }); });
  server.listen(0, '127.0.0.1', () => ready({ url: 'http://127.0.0.1:' + server.address().port, requests, stop: () => { server.close(); server.closeAllConnections(); } }));
});
