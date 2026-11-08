select u.apelido || ' nº' || e.numero || ' ' || to_char(e.data_ref,'DD/MM') || ' ' || coalesce(e.prompt_versao,'') as edicao,
       m.ordem, m.secao, m.verificada, coalesce(m.motivo_descarte,'') as motivo,
       m.titulo, coalesce(m.linha_fina,'') as linha_fina, coalesce(m.texto,'') as texto,
       (select string_agg(mf.papel || ' | ' || i.fonte || ' ' || to_char(i.publicado_em at time zone 'America/Sao_Paulo','DD/MM HH24:MI') || ' | ' ||
               (select string_agg(t.texto, ' ' order by t.ordem) from trecho t where t.item_id = i.id), E'\n    ' order by mf.papel, i.publicado_em)
          from materia_fonte mf join item i on i.id = mf.item_id where mf.materia_id = m.id) as fontes
from materia m join edicao e on e.id = m.edicao_id join usuario u on u.id = e.usuario_id
where e.modelo_chat like 'openai/%'
order by e.gerada_em, m.ordem;
